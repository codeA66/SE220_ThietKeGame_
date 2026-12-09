using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using DeadCells.Combat;
using NUnit.Framework;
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
            "BossDeath.Tests.EditMode.asmdef"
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
            Assert.AreEqual(new Vector2(24.0f, -0.75f), bounds.GetUltimateChainOrigin(0));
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
                hitStop.SetMenuPaused(true);
                Assert.IsTrue(BossUnscaledWait.IsMenuPaused(hitStop));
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
