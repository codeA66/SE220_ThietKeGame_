using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using DeadCells.Combat;
using DeadCells.HUD;
using DeadCells.RunFlow;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.UI;

namespace DeadCells.BossDeath.Tests
{
    public sealed class BossDeathDataAndAssemblyTests
    {
        private static readonly string[] ExpectedBossDeathReferences =
        {
            "Core",
            "Combat",
            "Player",
            "CameraSystem",
            "VFX",
            "RunFlow",
            "HUD",
            "UnityEngine.UI",
            "Unity.RenderPipelines.Universal.2D.Runtime"
        };

        private static readonly string[] ForbiddenBossDeathReferences =
        {
            "Enemies",
            "NhaGiamGiengChuong",
            "Unity.InputSystem",
            "Unity.RenderPipelines.Universal.Runtime"
        };

        private static readonly HashSet<string> AllowedBossDeathConsumers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "BossDeath.asmdef",
            "BossDeath.Editor.asmdef",
            "BossDeath.Tests.EditMode.asmdef",
            "BossDeath.Tests.PlayMode.asmdef"
        };

        private readonly List<UnityEngine.Object> _createdObjects = new List<UnityEngine.Object>();

        [Serializable]
        private sealed class AsmdefManifest
        {
            [SerializeField] private string name = string.Empty;
            [SerializeField] private string rootNamespace = string.Empty;
            [SerializeField] private string[] references = Array.Empty<string>();

            public string Name => name;
            public string RootNamespace => rootNamespace;
            public string[] References => references ?? Array.Empty<string>();
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
                }
            }

            _createdObjects.Clear();
            DarkFantasyHud.SetVisible(true);
        }

        [Test]
        public void BossDeathAsmdef_ContainsExactNineAllowedReferences_AndForbidsEnemiesOrNhaGiamGiengChuong()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string asmdefPath = Path.Combine(
                projectRoot,
                "Assets",
                "_Project",
                "Features",
                "BossDeath",
                "Scripts",
                "BossDeath.asmdef");

            Assert.IsTrue(File.Exists(asmdefPath), $"Missing BossDeath.asmdef at {asmdefPath}");

            AsmdefManifest bossManifest = JsonUtility.FromJson<AsmdefManifest>(File.ReadAllText(asmdefPath));
            Assert.IsNotNull(bossManifest);
            Assert.AreEqual("BossDeath", bossManifest.Name);
            Assert.AreEqual("DeadCells.BossDeath", bossManifest.RootNamespace);
            Assert.AreEqual(9, bossManifest.References.Length);
            CollectionAssert.AreEquivalent(ExpectedBossDeathReferences, bossManifest.References);

            for (int i = 0; i < ForbiddenBossDeathReferences.Length; i++)
            {
                CollectionAssert.DoesNotContain(bossManifest.References, ForbiddenBossDeathReferences[i]);
            }

            string bossDeathGuidRef = TryReadGuidReference(asmdefPath + ".meta");
            string projectAssetsRoot = Path.Combine(projectRoot, "Assets", "_Project");
            string[] allAsmdefs = Directory.GetFiles(projectAssetsRoot, "*.asmdef", SearchOption.AllDirectories);

            for (int i = 0; i < allAsmdefs.Length; i++)
            {
                string filePath = allAsmdefs[i];
                string fileName = Path.GetFileName(filePath);
                if (AllowedBossDeathConsumers.Contains(fileName))
                {
                    continue;
                }

                AsmdefManifest other = JsonUtility.FromJson<AsmdefManifest>(File.ReadAllText(filePath));
                Assert.IsNotNull(other, $"Failed to parse asmdef: {filePath}");

                for (int r = 0; r < other.References.Length; r++)
                {
                    string reference = other.References[r];
                    Assert.IsFalse(
                        string.Equals(reference, "BossDeath", StringComparison.OrdinalIgnoreCase),
                        $"Forbidden reverse reference to BossDeath found in {filePath}");

                    if (!string.IsNullOrEmpty(bossDeathGuidRef))
                    {
                        Assert.IsFalse(
                            string.Equals(reference, bossDeathGuidRef, StringComparison.OrdinalIgnoreCase),
                            $"Forbidden GUID reverse reference to BossDeath found in {filePath}");
                    }
                }
            }
        }

        [Test]
        public void BossDeathData_DefaultProfile_MatchesSpecCoordinateLawAndZeroBcStages()
        {
            BossDeathData data = Track(ScriptableObject.CreateInstance<BossDeathData>());

            Assert.AreEqual(0.75f, BossDeathData.CellsToUnits(1f), 1e-5f);
            Assert.AreEqual(4.5f, BossDeathData.CellsToUnits(6f), 1e-5f);
            Assert.AreEqual(2.25f, BossDeathData.CellsToUnits(3f), 1e-5f);
            Assert.AreEqual(1.125f, BossDeathData.PixelsToUnits(36f), 1e-5f);
            Assert.AreEqual(4.125f, BossDeathData.PixelsToUnits(132f), 1e-5f);
            Assert.AreEqual(27.0f, BossDeathData.CellsPer30HzToUnitsPerSec(1.2f), 1e-4f);
            Assert.AreEqual(0.25f, data.MvFlyArrivalRadiusUnits, 1e-5f);

            Assert.AreEqual(1.125f, data.HitboxRadiusUnits, 1e-5f);
            Assert.AreEqual(2.25f, data.HitboxWidthUnits, 1e-5f);
            Assert.AreEqual(4.125f, data.HitboxHeightUnits, 1e-5f);
            Assert.AreEqual(2.0625f, data.HitboxHalfHeightUnits, 1e-5f);
            Assert.AreEqual(0f, data.InvulnerabilityAfterHit, 1e-5f);
            Assert.That(data.MaxHealth, Is.InRange(1200, 1500));
            Assert.IsFalse(data.VictoryDescription.Contains("Phase 1"),
                "Victory description must not leak internal dev jargon like 'Phase 1'.");

            Assert.AreEqual(4, data.StageCount);
            AssertStage(data.GetStage(0), 0, 1.0f, true, DeathAction.None);
            AssertStage(data.GetStage(1), 1, 0.8f, false, DeathAction.ScytheThrow);
            AssertStage(data.GetStage(2), 2, 0.6f, false, DeathAction.BigScytheAttack);
            AssertStage(data.GetStage(3), 3, 0.3f, false, DeathAction.ScytheCombo);

            Assert.AreEqual(2.5f, data.HoverMinCenterYOffset, 1e-5f);
            Assert.AreEqual(4.8f, data.HoverMaxCenterYOffset, 1e-5f);
            Assert.AreEqual(2.5f, data.Phase0MinCenterYOffset, 1e-5f);
            Assert.AreEqual(4.5f, data.Phase0MaxCenterYOffset, 1e-5f);

            Assert.AreEqual(0.9f, data.BaseStunResist, 1e-5f);
            Assert.AreEqual(1, data.DiminishingStartHit);
            Assert.AreEqual(3, data.DiminishingImmuneHit);
            Assert.AreEqual(10f, data.DiminishingWindowSeconds, 1e-5f);

            foreach (DeathSkillId skillId in Enum.GetValues(typeof(DeathSkillId)))
            {
                BossDeathData.BossSkillConfig skill = data.GetSkill(skillId);
                Assert.IsNotNull(skill, $"Missing skill config for {skillId}");
                Assert.AreEqual(skillId, skill.SkillId);
            }

            Assert.AreEqual(2.2f, data.ScytheCombo.ChargeSeconds, 1e-5f);
            Assert.AreEqual(10.0f, data.ScytheCombo.CooldownSeconds, 1e-5f);
            Assert.AreEqual(2.0f, data.BigScytheAtkDown.ChargeSeconds, 1e-5f);
            Assert.AreEqual(6.0f, data.BigScytheAtkDown.CooldownSeconds, 1e-5f);
            Assert.AreEqual(0.8f, data.BigScytheAtkUp.ChargeSeconds, 1e-5f);
            Assert.AreEqual(1.2f, data.SoulShot.ChargeSeconds, 1e-5f);
            Assert.AreEqual(4.0f, data.SoulShot.CooldownSeconds, 1e-5f);
            Assert.AreEqual(4.5f, data.SoulShot.MinRangeUnits, 1e-5f);
            Assert.AreEqual(7.0f, data.SoulUltimate.ChargeSeconds, 1e-5f);

            Assert.AreEqual(6, data.SoulsRequired);
            Assert.AreEqual(3f, data.OrbOrbitCells, 1e-5f);
            Assert.AreEqual(2.25f, data.OrbOrbitUnits, 1e-5f);
            Assert.AreEqual(24f, data.ChainGrabRadiusPx, 1e-5f);
            Assert.AreEqual(0.75f, data.ChainGrabRadiusUnits, 1e-5f);
            Assert.AreEqual(7.0f, data.UltimateChargeSeconds, 1e-5f);
            Assert.AreEqual(2.4f, data.DrainEndTriggerSeconds, 1e-5f);
            Assert.AreEqual(4.0f, data.SpiralDurationSeconds, 1e-5f);
            Assert.AreEqual(6.0f, data.ChainMissTimeoutSeconds, 1e-5f);
            Assert.AreEqual(0.9f, data.NukeMaxHpRatio, 1e-5f);
            Assert.AreEqual(2.5f, data.PostUltimateAiLock, 1e-5f);
        }

        [Test]
        public void ArenaPrimitivesAndBossUi_ToggleStateCleanly_AndFlashEnforces3HzCap()
        {
            // DeathArenaBounds
            GameObject boundsGo = CreateGameObject("ArenaBounds");
            DeathArenaBounds bounds = boundsGo.AddComponent<DeathArenaBounds>();
            bounds.ConfigureFallbackBounds(-12.75f, 12.75f, 0f, 15f);
            Assert.AreEqual(25.5f, bounds.ArenaWidth, 1e-5f);
            Assert.AreEqual(15.0f, bounds.ArenaHeight, 1e-5f);
            // Death.hx:3071 Y-down->Y-up fix: low chains anchor above the arena floor (+1.25u) instead of buried at -0.75u.
            Assert.AreEqual(new Vector2(24.0f, 1.25f), bounds.GetUltimateChainOrigin(0));
            Assert.AreEqual(new Vector2(-24.75f, 1.25f), bounds.GetUltimateChainOrigin(1));
            Assert.AreEqual(new Vector2(-24.75f, 13.5f), bounds.GetUltimateChainOrigin(3));

            // DeathArenaWall
            GameObject wallGo = CreateGameObject("ArenaWall");
            GameObject wallVisual = CreateGameObject("WallVisual");
            wallVisual.transform.SetParent(wallGo.transform, false);
            BoxCollider2D wallCollider = wallGo.AddComponent<BoxCollider2D>();
            DeathArenaWall wall = wallGo.AddComponent<DeathArenaWall>();
            wall.Configure(wallCollider, wallVisual.transform, slideDuration: 0.8f, openOffsetY: 8f);
            wall.Open();

            Assert.IsFalse(wall.IsClosed);
            Assert.IsFalse(wallCollider.enabled);
            Assert.IsFalse(wallVisual.activeSelf);

            wall.Close(animate: true);
            Assert.IsTrue(wall.IsClosed);
            Assert.IsTrue(wallCollider.enabled);
            Assert.AreEqual(DeathArenaWall.GroundLayer, wallCollider.gameObject.layer);
            Assert.IsTrue(wallVisual.activeSelf);
            Assert.AreEqual(0f, wall.SlideProgress, 1e-5f);

            wall.Tick(0.4f);
            Assert.AreEqual(0.5f, wall.SlideProgress, 1e-4f);
            wall.Tick(0.45f);
            Assert.AreEqual(1f, wall.SlideProgress, 1e-5f);

            wall.Open();
            Assert.IsFalse(wall.IsClosed);
            Assert.IsFalse(wallCollider.enabled);

            wall.Close(animate: false);
            Assert.IsTrue(wall.IsClosed);
            Assert.AreEqual(1f, wall.SlideProgress, 1e-5f);

            // BossScreenFadeOverlay
            GameObject fadeGo = CreateGameObject("BossFade");
            CanvasGroup fadeGroup = fadeGo.AddComponent<CanvasGroup>();
            BossScreenFadeOverlay fade = fadeGo.AddComponent<BossScreenFadeOverlay>();
            fade.Configure(fadeGroup);

            fade.SetAlphaImmediate(1f);
            Assert.AreEqual(1f, fade.CurrentAlpha, 1e-5f);
            Assert.AreEqual(1f, fadeGroup.alpha, 1e-5f);
            Assert.IsTrue(fadeGroup.blocksRaycasts);

            fade.ResetImmediate();
            Assert.AreEqual(0f, fade.CurrentAlpha, 1e-5f);
            Assert.AreEqual(0f, fadeGroup.alpha, 1e-5f);
            Assert.IsFalse(fadeGroup.blocksRaycasts);

            Awaitable immediateFade = fade.FadeToAsync(0.5f, 0f, CancellationToken.None);
            Assert.IsTrue(immediateFade.IsCompleted);
            Assert.AreEqual(0.5f, fade.CurrentAlpha, 1e-5f);

            // BossHealthBarHud
            GameObject bossGo = CreateGameObject("MockBoss");
            Health bossHealth = bossGo.AddComponent<Health>();
            bossHealth.Initialize(1000, 0f);

            GameObject hudGo = CreateUiGameObject("BossHud");
            CanvasGroup hudGroup = hudGo.AddComponent<CanvasGroup>();
            RectTransform fillRect = CreateUiGameObject("Fill").GetComponent<RectTransform>();
            RectTransform trailRect = CreateUiGameObject("Trail").GetComponent<RectTransform>();
            Text nameText = CreateUiGameObject("Name").AddComponent<Text>();
            Text valueText = CreateUiGameObject("Value").AddComponent<Text>();

            BossHealthBarHud hud = hudGo.AddComponent<BossHealthBarHud>();
            hud.Configure(hudGroup, fillRect, trailRect, nameText, valueText);
            hud.Bind(bossHealth, "Death");

            Assert.AreEqual("Death", hud.DisplayName);
            Assert.AreEqual("Death", nameText.text);
            Assert.IsNotNull(nameText.font);
            Font catalogDisplayFont = HudFontCatalog.LoadDisplayFont();
            if (catalogDisplayFont != null)
            {
                Assert.AreSame(catalogDisplayFont, nameText.font,
                    "BossHealthBarHud must auto-resolve HudFontCatalog.LoadDisplayFont() on WebGL/runtime when _titleFont is unset.");
                Assert.AreSame(catalogDisplayFont, valueText.font,
                    "BossHealthBarHud value text must also resolve HudFontCatalog.LoadDisplayFont() instead of LegacyRuntime/Georgia.");
            }
            Assert.AreEqual(1f, hud.CurrentFillFraction, 1e-5f);

            hud.SetVisible(true, immediate: true);
            Assert.IsTrue(hud.IsVisible);
            Assert.AreEqual(1f, hud.CurrentAlpha, 1e-5f);
            Assert.AreEqual(1f, hudGroup.alpha, 1e-5f);

            Assert.IsTrue(bossHealth.TakeDamage(new DamageInfo(250, 1, 0f, 0f, false, bossGo)));
            Assert.AreEqual(0.75f, hud.CurrentFillFraction, 1e-5f);
            Assert.AreEqual(1f, hud.TrailFillFraction, 1e-5f);
            Assert.AreEqual(0.75f, fillRect.anchorMax.x, 1e-5f);

            hud.Tick(0.5f);
            Assert.Less(hud.TrailFillFraction, 1f);
            Assert.GreaterOrEqual(hud.TrailFillFraction, 0.75f);

            hud.SetVisible(false, immediate: false);
            Assert.IsFalse(hud.IsVisible);
            hud.Tick(0.075f);
            Assert.AreEqual(0.5f, hud.CurrentAlpha, 0.02f);
            hud.Tick(0.10f);
            Assert.AreEqual(0f, hud.CurrentAlpha, 1e-5f);

            // BossScreenFlashOverlay (<= 3 Hz photosensitivity cap)
            GameObject flashGo = CreateUiGameObject("BossFlash");
            CanvasGroup flashGroup = flashGo.AddComponent<CanvasGroup>();
            Image flashImage = flashGo.AddComponent<Image>();
            BossScreenFlashOverlay flash = flashGo.AddComponent<BossScreenFlashOverlay>();
            flash.Configure(flashImage, flashGroup);

            float now = 1.0f;
            flash.SetClock(() => now);

            Assert.IsTrue(flash.TryPulse(Color.white, 0.2f));
            Assert.Greater(flash.CurrentAlpha, 0f);

            now = 1.20f;
            Assert.IsFalse(flash.TryPulse(Color.white, 0.2f), "Second flash at +0.20s must be blocked by 3 Hz cap.");

            now = 1.35f;
            Assert.IsTrue(flash.TryPulse(Color.cyan, 0.2f), "Flash at +0.35s must be allowed by 3 Hz cap.");
            flash.Tick(0.25f);
            Assert.AreEqual(0f, flash.CurrentAlpha, 1e-5f);
            Assert.IsFalse(flash.IsFlashing);

            // BossUnscaledWait.Completed()
            Awaitable completedWait = BossUnscaledWait.Completed();
            Assert.IsTrue(completedWait.IsCompleted);
        }

        [Test]
        public void OverhaulRigsAndObjects_WallOrientationSkyRigFxGhostChainVisualsAndDefeatPanelEvent_WorkDeterministically()
        {
            // 1. DeathArenaWall +90 deg inward orientation flip (DeathArenaWall.hx:143-144)
            GameObject wallGo = CreateGameObject("RotatedArenaWall");
            GameObject visualGo = CreateGameObject("Visual");
            visualGo.transform.SetParent(wallGo.transform, false);
            visualGo.transform.localEulerAngles = new Vector3(0f, 0f, 90f);
            DeathArenaWall wall = wallGo.AddComponent<DeathArenaWall>();
            wall.Configure(wallGo.AddComponent<BoxCollider2D>(), visualGo.transform, inwardSign: -1);
            Assert.AreEqual(-1, wall.InwardSign);
            Assert.AreEqual(-1f, visualGo.transform.localScale.y, 1e-4f);
            wall.SetInwardSign(1);
            Assert.AreEqual(1f, visualGo.transform.localScale.y, 1e-4f);

            // 2. DeathArenaSkyRig perspective squash (0.454) + vortex/outer cloud rotation
            GameObject skyGo = CreateGameObject("Sky_Skeleton");
            GameObject perspGo = CreateGameObject("PerspectiveRoot");
            perspGo.transform.SetParent(skyGo.transform, false);
            GameObject vortexGo = CreateGameObject("vortex");
            vortexGo.transform.SetParent(perspGo.transform, false);
            GameObject outerCloudGo = CreateGameObject("cloud1");
            outerCloudGo.transform.SetParent(perspGo.transform, false);
            DeathArenaSkyRig skyRig = skyGo.AddComponent<DeathArenaSkyRig>();
            skyRig.Configure(perspGo.transform);

            Assert.AreEqual(DeathArenaSkyRig.PerspectiveScaleY, perspGo.transform.localScale.y, 1e-4f);
            Assert.AreEqual(2, skyRig.LayerCount);
            skyRig.Tick(2.0f);
            float vortexDelta = Mathf.DeltaAngle(0f, vortexGo.transform.localEulerAngles.z);
            float cloudDelta = Mathf.DeltaAngle(0f, outerCloudGo.transform.localEulerAngles.z);
            Assert.AreEqual(DeathArenaSkyRig.DefaultVortexDegreesPerSecond * 2.0f, vortexDelta, 0.05f);
            Assert.Greater(cloudDelta, 0f, "Outer cloud layers must subtly counter-rotate against the negative vortex rotation.");

            // 3. DeathArenaFxGhostController OneShotCooldown hides between bursts and staggers secondary
            GameObject fxGo = CreateGameObject("FxGhostFog");
            SpriteRenderer fog1 = CreateGameObject("fx_fog1").AddComponent<SpriteRenderer>();
            fog1.transform.SetParent(fxGo.transform, false);
            SpriteRenderer fog2 = CreateGameObject("fx_fog2").AddComponent<SpriteRenderer>();
            fog2.transform.SetParent(fxGo.transform, false);
            DeathArenaFxGhostController fxCtrl = fxGo.AddComponent<DeathArenaFxGhostController>();
            fxCtrl.RandomRange = (min, max) => min;
            fxCtrl.Configure(
                DeathArenaFxGhostController.PlaybackMode.OneShotCooldown,
                primaryRenderer: fog1,
                secondaryRenderer: fog2,
                alpha: 0.35f,
                minCooldownSeconds: 4.0f,
                maxCooldownSeconds: 6.0f,
                secondaryDelayMinSeconds: 0.5f,
                secondaryDelayMaxSeconds: 1.5f,
                fallbackClipDurationSeconds: 1.0f,
                startHiddenInOneShot: true);

            Assert.IsFalse(fxCtrl.IsPrimaryVisible, "OneShotCooldown must start hidden.");
            Assert.IsFalse(fxCtrl.IsSecondaryVisible, "OneShotCooldown secondary must start hidden.");
            fxCtrl.Tick(2.1f); // passes initial 2.0s cooldown (0.5 * minCooldown)
            Assert.IsTrue(fxCtrl.IsPrimaryVisible, "Primary burst must enable when cooldown fires.");
            Assert.IsFalse(fxCtrl.IsSecondaryVisible, "Secondary burst must wait for stagger delay.");
            fxCtrl.Tick(0.6f); // triggers secondary after 0.5s delay
            Assert.IsTrue(fxCtrl.IsSecondaryVisible);
            fxCtrl.Tick(0.6f); // primary finishes 1.0s clip; secondary still playing (0.6s < 1.0s)
            Assert.IsFalse(fxCtrl.IsPrimaryVisible, "Primary must cleanly disable SpriteRenderer after burst finishes.");
            Assert.IsTrue(fxCtrl.IsSecondaryVisible, "Secondary must remain visible until its own 1.0s clip completes.");
            fxCtrl.Tick(0.6f); // secondary finishes 1.0s clip
            Assert.IsFalse(fxCtrl.IsSecondaryVisible, "Secondary must cleanly disable SpriteRenderer after burst finishes.");

            // 4. DeathChainEntity defaults, multi-link sprite cycling, lit material, and grab-hold lifecycle
            Texture2D tex = Track(new Texture2D(4, 4, TextureFormat.RGBA32, false));
            Sprite s0 = Track(Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 32f));
            Sprite s1 = Track(Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 32f));
            Sprite holdSp = Track(Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 32f));
            Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default") ?? Shader.Find("Sprites/Default");
            Material litMat = Track(new Material(shader));

            GameObject targetGo = CreateGameObject("ChainTarget");
            targetGo.transform.position = new Vector3(4f, 0f, 0f);
            GameObject chainGo = CreateGameObject("ChainVisualTest");
            DeathChainEntity chain = chainGo.AddComponent<DeathChainEntity>();
            chain.AutoTickInUnityLifecycle = false;
            BossDeathPlayerTestHarness.SetPrivateField(chain, "_linkSprites", new[] { s0, s1 });
            BossDeathPlayerTestHarness.SetPrivateField(chain, "_linkMaterial", litMat);
            BossDeathPlayerTestHarness.SetPrivateField(chain, "_grabHoldLastFrameSprite", holdSp);

            Assert.AreEqual(0.625f, chain.SegmentSpacingUnits, 1e-4f);
            Assert.AreEqual("Actors", chain.SortingLayerName);
            Assert.AreEqual(-2, chain.SortingOrder);

            chain.Initialize(Vector2.zero, targetGo.transform, 0.75f, null);
            Assert.IsFalse(chain.IsGrabHoldVisible);
            chain.Tick(0.3f); // reaches target & grabs
            Assert.IsTrue(chain.HasGrabbed);
            Assert.IsTrue(chain.IsGrabHoldVisible, "Non-suppressed chain grab must display grab-hold sprite.");
            Transform link0 = chainGo.transform.Find("Link_0");
            Transform link1 = chainGo.transform.Find("Link_1");
            Assert.IsNotNull(link0);
            Assert.IsNotNull(link1);
            Assert.AreSame(s0, link0.GetComponent<SpriteRenderer>().sprite);
            Assert.AreSame(s1, link1.GetComponent<SpriteRenderer>().sprite);
            Assert.AreSame(litMat, link0.GetComponent<SpriteRenderer>().sharedMaterial);
            chain.SetActive(false);
            Assert.IsFalse(chain.IsGrabHoldVisible, "SetActive(false) must hide grab-hold sprite.");

            // 5. DefeatScreen.PanelShown hides DarkFantasyHud & BossHealthBarHud via BossEncounterController
            GameObject runGo = CreateGameObject("RunSession_PanelShown");
            Health playerHp = runGo.AddComponent<Health>();
            playerHp.RestoreFull();
            RunSession runSession = runGo.AddComponent<RunSession>();
            BossDeathPlayerTestHarness.SetPrivateField(runSession, "_playerHealth", playerHp);
            BossDeathPlayerTestHarness.InvokePrivateMethod(runSession, "OnEnable");

            GameObject panelGo = CreateUiGameObject("DefeatPanel");
            panelGo.SetActive(false);
            DefeatScreen defeatScreen = CreateGameObject("DefeatScreen_PanelShown").AddComponent<DefeatScreen>();
            BossDeathPlayerTestHarness.SetPrivateField(defeatScreen, "_run", runSession);
            BossDeathPlayerTestHarness.SetPrivateField(defeatScreen, "_panel", panelGo);
            BossDeathPlayerTestHarness.InvokePrivateMethod(defeatScreen, "OnEnable");

            GameObject bossHudGo = CreateUiGameObject("BossHud_PanelShown");
            BossHealthBarHud bossHud = bossHudGo.AddComponent<BossHealthBarHud>();
            bossHud.Configure(bossHudGo.AddComponent<CanvasGroup>(), null, null, null);
            bossHud.SetVisible(true, immediate: true);

            BossEncounterController encounter = CreateGameObject("Encounter_PanelShown").AddComponent<BossEncounterController>();
            encounter.Configure(
                runSession: runSession,
                player: null,
                bounds: null,
                bossHealthBarHud: bossHud,
                defeatScreen: defeatScreen);

            DarkFantasyHud.SetVisible(true);
            int panelShownEvents = 0;
            defeatScreen.PanelShown += () => panelShownEvents++;

            Assert.IsTrue(runSession.CompleteRun());
            Assert.AreEqual(1, panelShownEvents);
            Assert.IsFalse(DarkFantasyHud.IsVisible, "DefeatScreen.PanelShown must hide DarkFantasyHud in DeathArena.");
            Assert.IsFalse(bossHud.IsVisible, "DefeatScreen.PanelShown must hide BossHealthBarHud in DeathArena.");

            BossDeathPlayerTestHarness.InvokePrivateMethod(encounter, "OnDisable");
            BossDeathPlayerTestHarness.InvokePrivateMethod(defeatScreen, "OnDisable");
            BossDeathPlayerTestHarness.InvokePrivateMethod(runSession, "OnDisable");
        }

        [Test]
        public void BossDeathDataAndUnscaledPrimitives_SeparateLinearVsMvFlyVelocities_AndPauseWhileMenuOpen()
        {
            BossDeathData data = Track(ScriptableObject.CreateInstance<BossDeathData>());

            // Linear 30 Hz projectile cells/tick (frict = 1.0) vs non-linear MvFly speed multiplier (frict = 0.7, accel = 0.04 * speed)
            Assert.AreEqual(27.0f, data.ScytheThrow.LinearProjectileSpeedUnitsPerSec, 1e-4f);
            Assert.AreEqual(9.0f, data.SoulShot.LinearProjectileSpeedUnitsPerSec, 1e-4f);
            Assert.AreEqual(21.0f, BossDeathData.MvFlyTerminalUnitsPerSec(data.ScytheCombo.Speed), 1e-4f);
            Assert.AreEqual(7.5f, BossDeathData.MvFlyTerminalUnitsPerSec(data.ScytheCombo.MoveSpeed), 1e-4f);
            Assert.IsNull(typeof(BossDeathData.BossSkillConfig).GetProperty("SpeedUnitsPerSec"),
                "Misleading 157.5 u/s SpeedUnitsPerSec property must be removed from BossSkillConfig.");
            Assert.IsNull(typeof(BossDeathData.BossSkillConfig).GetProperty("MoveSpeedUnitsPerSec"),
                "Misleading MoveSpeedUnitsPerSec property must be removed from BossSkillConfig.");

            // Type-safe #if UNITY_EDITOR populate helper for T06 importer
            Color customFlesh = new Color32(237, 251, 255, 255);
            Color customInner = new Color32(115, 242, 255, 255);
            Color customOuter = new Color32(88, 48, 120, 255);
            data.SetEditorCombatStats(1400, 1.1f, customFlesh, customInner, customOuter);
            Assert.AreEqual(1400, data.MaxHealth);
            Assert.AreEqual(1.1f, data.DamageScale, 1e-5f);

            // Menu-pause freeze on BossUnscaledWait and BossScreenFadeOverlay
            GameObject hitStopGo = CreateGameObject("MenuPauseHitStop");
            HitStop hitStop = hitStopGo.AddComponent<HitStop>();

            GameObject fadeGo = CreateUiGameObject("PauseAwareFade");
            CanvasGroup fadeGroup = fadeGo.AddComponent<CanvasGroup>();
            BossScreenFadeOverlay fade = fadeGo.AddComponent<BossScreenFadeOverlay>();
            fade.Configure(fadeGroup);
            fade.SetHitStop(hitStop);
            fade.SetAlphaImmediate(0f);

            try
            {
                BossUnscaledWait.GlobalMenuPausePredicate = null;

                // While HitStop.IsMenuPaused is true, elapsed time and fade alpha must NOT advance
                // EVEN when callers invoke the 0-arg / default BossUnscaledWait overload (hitStop: null)!
                hitStop.SetMenuPaused(true);
                Assert.IsTrue(BossUnscaledWait.IsMenuPaused(hitStop));
                Assert.IsTrue(BossUnscaledWait.IsMenuPaused(),
                    "Default 0-arg BossUnscaledWait.IsMenuPaused() must detect active scene HitStop.IsMenuPaused.");
                Assert.AreEqual(0.25f, BossUnscaledWait.AccumulateUnscaledDelta(0.25f, 0.5f), 1e-5f,
                    "Default 2-arg AccumulateUnscaledDelta(elapsed, dt) must freeze while scene HitStop is menu-paused.");
                Assert.AreEqual(0.25f, BossUnscaledWait.AccumulateUnscaledDelta(0.25f, 0.5f, hitStop), 1e-5f);

                float fadeElapsed = 0f;
                Assert.IsFalse(fade.AdvanceFadeStep(0f, 1f, 1.0f, ref fadeElapsed, 0.5f));
                Assert.AreEqual(0f, fadeElapsed, 1e-5f);
                Assert.AreEqual(0f, fade.CurrentAlpha, 1e-5f);

                // Releasing menu pause resumes unscaled progress normally
                hitStop.SetMenuPaused(false);
                Assert.IsFalse(BossUnscaledWait.IsMenuPaused(hitStop));
                Assert.AreEqual(0.75f, BossUnscaledWait.AccumulateUnscaledDelta(0.25f, 0.5f, hitStop), 1e-5f);

                Assert.IsFalse(fade.AdvanceFadeStep(0f, 1f, 1.0f, ref fadeElapsed, 0.5f));
                Assert.AreEqual(0.5f, fadeElapsed, 1e-5f);
                Assert.AreEqual(0.5f, fade.CurrentAlpha, 1e-5f);

                // Optional predicate also pauses cleanly without HitStop
                Assert.IsFalse(fade.AdvanceFadeStep(0f, 1f, 1.0f, ref fadeElapsed, 0.5f, isMenuPaused: () => true));
                Assert.AreEqual(0.5f, fadeElapsed, 1e-5f);
                Assert.AreEqual(0.5f, fade.CurrentAlpha, 1e-5f);

                Assert.IsTrue(fade.AdvanceFadeStep(0f, 1f, 1.0f, ref fadeElapsed, 0.5f, isMenuPaused: () => false));
                Assert.AreEqual(1.0f, fade.CurrentAlpha, 1e-5f);
            }
            finally
            {
                BossUnscaledWait.GlobalMenuPausePredicate = null;
                Time.timeScale = 1f;
            }
        }

        [Test]
        public void BossDeathImportedAssets_ExistAt32Ppu_WithNormalsTracksCdbDataAndGlobalWebGlFonts()
        {
            BossDeathData asset = AssetDatabase.LoadAssetAtPath<BossDeathData>(
                "Assets/_Project/Features/BossDeath/Data/BossDeathData.asset");
            Assert.IsNotNull(asset, "BossDeathData.asset must be generated by BossDeathAssetImporter.");
            Assert.That(asset.MaxHealth, Is.InRange(1800, 2100), "Rebalanced Phase 1 Boss HP validated via AGS combat-ttk simulation.");
            Assert.AreEqual(4, asset.StageCount);
            Assert.AreEqual(1, asset.SoulsHarvestedOnStageEscalation, "Escalation harvest awards 1 soul per stage escalation for fair Ulti cadence.");
            Assert.That(asset.NukeMaxHpRatio, Is.InRange(0.50f, 0.65f), "SoulUltimate nuke damage ratio must stay punishing yet survivable.");
            Assert.That(asset.ChainMissTimeoutSeconds, Is.InRange(2.5f, 4.5f), "SoulUltimate chain miss timeout must keep dodging fair and responsive.");
            Assert.GreaterOrEqual(asset.SoulUltimate.CooldownSeconds, 24f, "Round 2 SoulUltimate cooldown must prevent back-to-back Ulti spam.");
            Assert.Greater(asset.GetStage(3).SpeedMultiplier, 1.25f, "Stage 3 must escalate boss combat tempo.");

            // Playtest-tuned combat skill timings & scaled normal damage bounds [16, 36]
            Assert.AreEqual(1.55f, asset.ScytheCombo.ChargeSeconds, 1e-4f);
            Assert.AreEqual(7.0f, asset.ScytheCombo.CooldownSeconds, 1e-4f);
            Assert.AreEqual(1.45f, asset.BigScytheAtkDown.ChargeSeconds, 1e-4f);
            Assert.AreEqual(4.5f, asset.BigScytheAtkDown.CooldownSeconds, 1e-4f);
            Assert.AreEqual(5.5f, asset.ScytheThrow.CooldownSeconds, 1e-4f);
            Assert.AreEqual(0.85f, asset.SoulShot.ChargeSeconds, 1e-4f);
            Assert.AreEqual(3.2f, asset.SoulShot.CooldownSeconds, 1e-4f);
            Assert.AreEqual(7.0f, asset.SoulUltimate.ChargeSeconds, 1e-4f);
            Assert.GreaterOrEqual(asset.SoulUltimate.CooldownSeconds, 15f, "SoulUltimate cooldown must prevent rapid back-to-back Ulti spam.");
            Assert.AreEqual(2.5f, asset.SoulUltimate.Speed, 1e-4f,
                "SoulUltimate speed must preserve data.cdb props.speed == 2.5.");

            // Every generated VfxDefinition in DeathVfxConfigs must have > 0 frames and bind its exact parity material:
            // sbFx/sbFxBack boss attack VFX -> Mat_BossDeath_FxAlpha (DeadCells/BossDeathFxAlpha2D);
            // true additive FX (HomingSoul, SoulShard, InterphaseScream) -> Mat_BossDeath_Additive!
            Material expectedFxAlphaMat = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/_Project/Features/BossDeath/Data/Mat_BossDeath_FxAlpha.mat");
            Material expectedAddMat = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/_Project/Features/BossDeath/Data/Mat_BossDeath_Additive.mat");
            Material expectedP2AddMat = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/_Project/Features/BossDeath/Data/Mat_BossDeathP2_Additive.mat");
            Material expectedP2FxAlphaMat = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/_Project/Features/BossDeath/Data/Mat_BossDeathP2_FxAlpha.mat");
            Material expectedParticle2DMat = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/_Project/Features/BossDeath/Data/Mat_BossDeath_Particle2D.mat");
            Assert.IsNotNull(expectedFxAlphaMat, "Missing Mat_BossDeath_FxAlpha.mat.");
            Assert.AreEqual("DeadCells/BossDeathFxAlpha2D", expectedFxAlphaMat.shader.name);
            Assert.IsNotNull(expectedAddMat, "Missing Mat_BossDeath_Additive.mat.");
            Assert.IsNotNull(expectedP2AddMat, "Missing Mat_BossDeathP2_Additive.mat.");
            Assert.IsNotNull(expectedP2FxAlphaMat, "Missing Mat_BossDeathP2_FxAlpha.mat.");
            Assert.AreEqual("DeadCells/BossDeathFxAlpha2D", expectedP2FxAlphaMat.shader.name);
            Assert.IsNotNull(expectedParticle2DMat, "Missing Mat_BossDeath_Particle2D.mat.");

            var trueAdditiveVfxNames = new HashSet<string>(StringComparer.Ordinal)
            {
                "Vfx_Death_HomingSoul",
                "Vfx_Death_SoulShard",
                "Vfx_Death_InterphaseScream"
            };

            string[] vfxGuids = AssetDatabase.FindAssets("t:VfxDefinition", new[] { "Assets/_Project/Features/BossDeath/Data/DeathVfxConfigs" });
            Assert.GreaterOrEqual(vfxGuids.Length, 28, "Expected >= 28 VfxDefinitions (23 Phase 1 parity + 5 Phase 2 VFX).");
            for (int i = 0; i < vfxGuids.Length; i++)
            {
                string vfxPath = AssetDatabase.GUIDToAssetPath(vfxGuids[i]);
                DeadCells.VFX.VfxDefinition vfxDef = AssetDatabase.LoadAssetAtPath<DeadCells.VFX.VfxDefinition>(vfxPath);
                Assert.IsNotNull(vfxDef, $"Failed to load VfxDefinition at {vfxPath}");
                Assert.IsNotNull(vfxDef.Frames, $"Null Frames array on VfxDefinition at {vfxPath}");
                Assert.Greater(vfxDef.Frames.Length, 0, $"VfxDefinition at {vfxPath} has 0 frames!");
                Assert.IsNotNull(vfxDef.MaterialOverride, $"Boss VFX '{vfxPath}' must bind an explicit parity material override.");

                if (vfxDef.name.StartsWith("Vfx_P2_", StringComparison.Ordinal))
                {
                    Assert.AreSame(expectedP2FxAlphaMat, vfxDef.MaterialOverride,
                        $"Phase 2 VFX '{vfxDef.name}' must bind Mat_BossDeathP2_FxAlpha (DeadCells/BossDeathFxAlpha2D).");
                }
                else if (trueAdditiveVfxNames.Contains(vfxDef.name))
                {
                    Assert.AreSame(expectedAddMat, vfxDef.MaterialOverride,
                        $"True additive VFX '{vfxDef.name}' must bind Mat_BossDeath_Additive.");
                }
                else
                {
                    Assert.AreSame(expectedFxAlphaMat, vfxDef.MaterialOverride,
                        $"sbFx/sbFxBack attack VFX '{vfxDef.name}' must bind Mat_BossDeath_FxAlpha (DeadCells/BossDeathFxAlpha2D).");
                }
            }

            Assert.IsNotNull(asset.SoulShot.ExecuteVfx);
            Assert.IsNotNull(asset.SoulShot.ExecuteVfx.Frames);
            Assert.AreEqual(8, asset.SoulShot.ExecuteVfx.Frames.Length,
                "Vfx_Death_HomingSoul must contain all 8 FXAmesChercheuse0..7 sprite frames.");
            Assert.IsNotNull(asset.Vfx.BigScythePreshotBeamVfx);
            Assert.IsNotNull(asset.Vfx.SoulDrainEndVfx);

            // Split fxAtkexplosion_end: 27-frame implosion charge (0007..0033) vs 12-frame instant detonation blast (0034..0045)
            Assert.IsNotNull(asset.Vfx.SoulBlastChargeVfx, "BossDeathData.Vfx missing split SoulBlastChargeVfx.");
            Assert.AreEqual(27, asset.Vfx.SoulBlastChargeVfx.Frames.Length,
                "Vfx_Death_SoulBlastCharge must contain exactly 27 charge frames (FXAtkExplosion_0007..0033).");
            Assert.IsNotNull(asset.Vfx.SoulBlastExplosionVfx, "BossDeathData.Vfx missing SoulBlastExplosionVfx.");
            Assert.AreEqual(12, asset.Vfx.SoulBlastExplosionVfx.Frames.Length,
                "Vfx_Death_SoulBlastExplosion must contain exactly 12 instant blast frames (FXAtkExplosion_0034..0045).");
            Assert.IsNotNull(asset.Vfx.BigScytheDeleteDownVfx, "BossDeathData.Vfx missing BigScytheDeleteDownVfx.");
            Assert.IsNotNull(asset.Vfx.BigScytheDeleteUpVfx, "BossDeathData.Vfx missing BigScytheDeleteUpVfx.");
            Assert.IsNotNull(asset.Vfx.BigScythePreshotGradientVfx, "BossDeathData.Vfx missing BigScythePreshotGradientVfx.");
            Assert.IsNotNull(asset.Vfx.SoulDrainLoopVfx, "BossDeathData.Vfx missing SoulDrainLoopVfx.");
            Assert.IsNotNull(asset.Vfx.ScytheBackingAuraVfx, "BossDeathData.Vfx missing ScytheBackingAuraVfx.");

            DeathSkillId[] normalSkills =
            {
                DeathSkillId.ScytheCombo,
                DeathSkillId.BigScytheAtkDown,
                DeathSkillId.BigScytheAtkUp,
                DeathSkillId.ScytheThrow,
                DeathSkillId.SoulShot,
                DeathSkillId.SoulBlast
            };
            for (int i = 0; i < normalSkills.Length; i++)
            {
                int scaled = asset.GetScaledDamage(asset.GetSkill(normalSkills[i]));
                Assert.That(scaled, Is.InRange(16, 36), $"Scaled normal damage out of [16,36] for {normalSkills[i]}");
            }

            // Bip001 Spine2 chest track parsed from Adele_tracks.json drain_load ([400, 310] -> (0, +0.75u) from center)
            Vector2 drainChest = asset.GetChestOffsetFromCenter("drain_load", 0, 1);
            Assert.AreEqual(0f, drainChest.x, 0.05f);
            Assert.AreEqual(0.75f, drainChest.y, 0.05f);

            // Core SFX & music wired
            Assert.IsNotNull(asset.Audio.InterphaseScreamSfx);
            Assert.IsNotNull(asset.Audio.BossIntroSfx);
            Assert.IsNotNull(asset.Audio.BossWinJingleSfx);
            Assert.IsNotNull(asset.Audio.ArenaIntroMusic);
            Assert.IsNotNull(asset.Audio.ArenaLoopMusic);
            Assert.IsNotNull(asset.ScytheCombo.SfxCharge);
            Assert.IsNotNull(asset.ScytheCombo.SfxRelease);
            Assert.IsNotNull(asset.SoulShot.SfxHit);

            // All 23 Phase 1 .wav clips (+ 26 Phase 2 .wav clips) must deserialize with valid 44.1 kHz PCM samples
            string[] wavGuids = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/_Project/Features/BossDeath/Audio" });
            Assert.GreaterOrEqual(wavGuids.Length, 26);
            int wavCount = 0;
            int phase2WavCount = 0;
            for (int i = 0; i < wavGuids.Length; i++)
            {
                string clipPath = AssetDatabase.GUIDToAssetPath(wavGuids[i]);
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(clipPath);
                Assert.IsNotNull(clip, $"Failed to load AudioClip at {clipPath}");
                Assert.Greater(clip.samples, 0, $"Zero PCM samples in {clipPath}");
                if (clipPath.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                {
                    if (clipPath.StartsWith("Assets/_Project/Features/BossDeath/Audio/Phase2/", StringComparison.OrdinalIgnoreCase))
                    {
                        phase2WavCount++;
                    }
                    else
                    {
                        wavCount++;
                    }

                    Assert.AreEqual(44100, clip.frequency, $"Expected 44.1 kHz PCM WAV at {clipPath}");
                }
            }

            Assert.AreEqual(23, wavCount);
            Assert.AreEqual(26, phase2WavCount);

            // 32 PPU + Point filter + _NormalMap secondary texture on key character & sub-entity sprites
            string[] keySprites =
            {
                "Assets/_Project/Art/Characters/Bosses/Death/Adele/idle_00.png",
                "Assets/_Project/Art/Characters/Bosses/Death/AdeleSythe/lanceFaux_00.png",
                "Assets/_Project/Art/Characters/Bosses/Death/AdeleSytheProjectile/lanceFaux_00.png",
                "Assets/_Project/Art/Characters/Bosses/Death/ChainAndWall/RottingCorps0.png",
                "Assets/_Project/Art/Characters/Bosses/Death/ChainAndWall/WallCorps0.png"
            };
            for (int i = 0; i < keySprites.Length; i++)
            {
                string spPath = keySprites[i];
                Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(spPath);
                Assert.IsNotNull(sp, $"Missing Sprite at {spPath}");
                Assert.AreEqual(32f, sp.pixelsPerUnit, 1e-4f, $"Expected 32 PPU on {spPath}");

                var texImporter = AssetImporter.GetAtPath(spPath) as TextureImporter;
                Assert.IsNotNull(texImporter);
                Assert.AreEqual(FilterMode.Point, texImporter.filterMode);

                string normPath = spPath.Substring(0, spPath.Length - 4) + "_n.png";
                var normImporter = AssetImporter.GetAtPath(normPath) as TextureImporter;
                Assert.IsNotNull(normImporter, $"Missing paired normal map at {normPath}");
                Assert.AreEqual(TextureImporterType.NormalMap, normImporter.textureType);

                SecondarySpriteTexture[] secondaries = texImporter.secondarySpriteTextures;
                Assert.IsNotNull(secondaries);
                bool hasNormalBinding = false;
                for (int s = 0; s < secondaries.Length; s++)
                {
                    if (secondaries[s].name == "_NormalMap" && secondaries[s].texture != null)
                    {
                        hasNormalBinding = true;
                        break;
                    }
                }

                Assert.IsTrue(hasNormalBinding, $"Missing _NormalMap secondary texture binding on {spPath}");
            }

            // Sampled Adele pixels must be LUT-baked (zero raw (R, 127, 0) olive LUT coordinates)
            Texture2D adeleIdleTex = AssetDatabase.LoadAssetAtPath<Texture2D>(
                "Assets/_Project/Art/Characters/Bosses/Death/Adele/idle_00.png");
            Assert.IsNotNull(adeleIdleTex);
            Color32[] pixels = adeleIdleTex.GetPixels32();
            int opaquePixels = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 c = pixels[i];
                if (c.a == 0)
                {
                    continue;
                }

                opaquePixels++;
                Assert.IsFalse(c.g == 127 && c.b == 0, $"Unbaked olive LUT pixel ({c.r},{c.g},{c.b}) found in idle_00.png");
            }

            Assert.Greater(opaquePixels, 100);

            // Materials: DeadCells/MobFleshSwapLit2D (#EDFBFF) and additive material (never Default-Material)
            Material litMat = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/_Project/Features/BossDeath/Data/Mat_BossDeath_Lit2D.mat");
            Assert.IsNotNull(litMat);
            Assert.AreEqual("DeadCells/MobFleshSwapLit2D", litMat.shader.name);
            Color32 flesh32 = litMat.GetColor("_FleshColor");
            Assert.AreEqual(237, flesh32.r);
            Assert.AreEqual(251, flesh32.g);
            Assert.AreEqual(255, flesh32.b);

            Material addMat = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/_Project/Features/BossDeath/Data/Mat_BossDeath_Additive.mat");
            Assert.IsNotNull(addMat);
            Assert.AreNotEqual("Sprites/Default", addMat.shader.name);

            // Death_ArenaWall.prefab must NOT include SpectralRimGlow (removed green collider-box rim)
            GameObject arenaWallPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Project/Features/BossDeath/Prefabs/Death_ArenaWall.prefab");
            Assert.IsNotNull(arenaWallPrefab, "Death_ArenaWall.prefab must exist.");
            Assert.IsNull(arenaWallPrefab.transform.Find("Visual/SpectralRimGlow"),
                "Death_ArenaWall.prefab must NOT contain Visual/SpectralRimGlow.");
            Transform[] wallTransforms = arenaWallPrefab.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < wallTransforms.Length; i++)
            {
                Assert.AreNotEqual("SpectralRimGlow", wallTransforms[i].name,
                    "Death_ArenaWall.prefab must NOT carry any SpectralRimGlow child.");
            }

            // Environment parallax fx_ghost groups + skeleton.png + Boss_Death.controller
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Sprite>(
                "Assets/_Project/Art/Environment/DeathArena/skeleton.png"));
            string[] ghostPrefixes = { "fx_glow", "fx_fog1", "fx_fog2", "fx_ghost1", "fx_phantom", "fx_spectre1", "fx_spectre2", "fx_spectre3" };
            for (int i = 0; i < ghostPrefixes.Length; i++)
            {
                string[] hits = AssetDatabase.FindAssets(ghostPrefixes[i], new[] { "Assets/_Project/Art/Environment/DeathArena" });
                Assert.Greater(hits.Length, 0, $"Missing fx_ghost parallax group {ghostPrefixes[i]}");
            }

            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(
                "Assets/_Project/Features/BossDeath/Animations/Boss_Death.controller");
            Assert.IsNotNull(controller);
            Assert.GreaterOrEqual(controller.animationClips.Length, 25);

            // Boss_Death.controller must carry real exit-time state-to-state transitions (zero frozen load/end clips!)
            int exitTimeTransitionCount = 0;
            ChildAnimatorState[] bossStates = controller.layers[0].stateMachine.states;
            for (int s = 0; s < bossStates.Length; s++)
            {
                AnimatorStateTransition[] transitions = bossStates[s].state.transitions;
                for (int t = 0; t < transitions.Length; t++)
                {
                    if (transitions[t].hasExitTime)
                    {
                        exitTimeTransitionCount++;
                    }
                }
            }

            Assert.Greater(exitTimeTransitionCount, 0,
                "Boss_Death.controller must define exit-time state-to-state transitions (load->charge, end->delete->idle, implosion->loop).");
            Assert.GreaterOrEqual(exitTimeTransitionCount, 12,
                $"Expected >= 12 exit-time transitions on Boss_Death.controller, found {exitTimeTransitionCount}.");

            // Curated Vietnamese OFL fonts + global WebGL Stage 1-3 bootstrap (HudFontCatalog + PlayerHUD.prefab)
            Font displayFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/_Project/Art/Fonts/crimson_pro_bold.ttf");
            Font bodyFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/_Project/Art/Fonts/crimson_pro_regular.ttf");
            Font monoFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/_Project/Art/Fonts/jetbrains_mono_regular.ttf");
            Assert.IsNotNull(displayFont);
            Assert.IsNotNull(bodyFont);
            Assert.IsNotNull(monoFont);

            Assert.AreSame(displayFont, HudFontCatalog.LoadDisplayFont(),
                "Resources/HudFontCatalog.asset must deliver crimson_pro_bold.ttf across all WebGL stages.");

            GameObject playerHudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Project/Features/HUD/Prefabs/PlayerHUD.prefab");
            Assert.IsNotNull(playerHudPrefab);
            DarkFantasyHud prefabHud = playerHudPrefab.GetComponent<DarkFantasyHud>();
            Assert.IsNotNull(prefabHud, "PlayerHUD.prefab must carry DarkFantasyHud with wired _customSerifFont for Stage 1 & 2 WebGL.");
            var hudSerialized = new SerializedObject(prefabHud);
            Assert.AreSame(displayFont, hudSerialized.FindProperty("_customSerifFont").objectReferenceValue);
        }

        private GameObject CreateGameObject(string objectName)
        {
            var go = new GameObject(objectName);
            _createdObjects.Add(go);
            return go;
        }

        private GameObject CreateUiGameObject(string objectName)
        {
            var go = new GameObject(objectName, typeof(RectTransform));
            _createdObjects.Add(go);
            return go;
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            _createdObjects.Add(obj);
            return obj;
        }

        private static void AssertStage(
            BossDeathData.EscalationStageConfig stage,
            int expectedIndex,
            float expectedThreshold,
            bool expectedSickles,
            DeathAction expectedForcedAction)
        {
            Assert.IsNotNull(stage);
            Assert.AreEqual(expectedIndex, stage.StageIndex);
            Assert.AreEqual(expectedThreshold, stage.HpThresholdRatio, 1e-5f);
            Assert.AreEqual(expectedSickles, stage.SicklesEnabled);
            Assert.AreEqual(expectedForcedAction, stage.ForcedAction);
        }

        private static string TryReadGuidReference(string metaPath)
        {
            if (!File.Exists(metaPath))
            {
                return null;
            }

            string content = File.ReadAllText(metaPath);
            Match match = Regex.Match(content, @"^guid:\s*([0-9a-f]{32})\s*$", RegexOptions.Multiline);
            return match.Success ? $"GUID:{match.Groups[1].Value}" : null;
        }
    }
}
