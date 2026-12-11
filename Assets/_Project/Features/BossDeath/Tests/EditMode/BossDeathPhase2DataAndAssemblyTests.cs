using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using DeadCells.Combat;
using NUnit.Framework;
using UnityEngine;

namespace DeadCells.BossDeath.Tests
{
    public sealed class BossDeathPhase2DataAndAssemblyTests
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

        private readonly List<UnityEngine.Object> _createdObjects = new List<UnityEngine.Object>();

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
        public void BossDeathAsmdef_RemainsStrictlyAtNineReferences_WithZeroForbiddenOrReverseDependencies()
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
            Assert.AreEqual(9, bossManifest.References.Length, "BossDeath.asmdef must remain locked at exactly 9 references.");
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
        public void DeathEnumsAndPhase2Enums_PreserveExistingOrdinals_AndAppendExpectedPhase2Members()
        {
            Assert.AreEqual(0, (int)BossEncounterState.Idle);
            Assert.AreEqual(7, (int)BossEncounterState.Aborted);
            Assert.AreEqual(8, (int)BossEncounterState.FakeVictoryLure);
            Assert.AreEqual(9, (int)BossEncounterState.Phase2Awakening);

            Assert.AreEqual(0, (int)EncounterPhaseHandoffMode.Immediate);
            Assert.AreEqual(1, (int)EncounterPhaseHandoffMode.FakeVictoryExitAmbush);
            Assert.AreEqual(EncounterPhaseHandoffMode.Immediate, default(EncounterPhaseHandoffMode));

            Assert.AreEqual(0, (int)DeathPhase2Action.None);
            Assert.AreEqual(1, (int)DeathPhase2Action.GuillotineDive);
            Assert.AreEqual(2, (int)DeathPhase2Action.SpireLattice);
            Assert.AreEqual(3, (int)DeathPhase2Action.BlinkReap);
            Assert.AreEqual(4, (int)DeathPhase2Action.CrossRend);
            Assert.AreEqual(5, (int)DeathPhase2Action.VoltaicLance);
            Assert.AreEqual(6, (int)DeathPhase2Action.EclipseJudgement);

            Assert.AreEqual(0, (int)DeathPhase2SkillId.P2_01_GuillotineDive);
            Assert.AreEqual(1, (int)DeathPhase2SkillId.P2_02_SpireLattice);
            Assert.AreEqual(2, (int)DeathPhase2SkillId.P2_03_BlinkReap);
            Assert.AreEqual(3, (int)DeathPhase2SkillId.P2_04_CrossRend);
            Assert.AreEqual(4, (int)DeathPhase2SkillId.P2_05_VoltaicLance);
            Assert.AreEqual(5, (int)DeathPhase2SkillId.P2_ULT_EclipseJudgement);

            Assert.AreEqual(0, (int)DeathPhase2Stage.Stage2A);
            Assert.AreEqual(1, (int)DeathPhase2Stage.Stage2B);

            Assert.AreEqual(0, (int)RhythmPairId.None);
            Assert.AreEqual(1, (int)RhythmPairId.SpireToLance);
            Assert.AreEqual(2, (int)RhythmPairId.CrossToBlink);
            Assert.AreEqual(3, (int)RhythmPairId.BlinkToGuillotine);
        }

        [Test]
        public void DeathBossController_ImplementsIBossDefeatSequenceInfo_AndHandlesUninitializedDefeatStateSafely()
        {
            var bossGo = new GameObject("Phase1DefeatInfoTest");
            _createdObjects.Add(bossGo);
            bossGo.AddComponent<Health>();
            DeathBossController controller = bossGo.AddComponent<DeathBossController>();

            Assert.IsInstanceOf<IBossDefeatSequenceInfo>(controller);
            var info = (IBossDefeatSequenceInfo)controller;

            // Negative control: before InitializeCore/DefeatState creation, properties safely return false
            Assert.IsFalse(info.PlayedWinJingle);
            Assert.IsFalse(info.WasSkipped);

            BossDeathData data = ScriptableObject.CreateInstance<BossDeathData>();
            _createdObjects.Add(data);
            controller.InitializeForTests(data);
            Assert.IsNotNull(controller.DefeatState);
            Assert.IsFalse(info.PlayedWinJingle);
            Assert.IsFalse(info.WasSkipped);

            PropertyInfo playedJingleProp = typeof(DeathDefeatState).GetProperty(
                nameof(DeathDefeatState.PlayedWinJingle),
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.IsNotNull(playedJingleProp);
            playedJingleProp.SetValue(controller.DefeatState, true);
            BossDeathPlayerTestHarness.SetPrivateField(controller.DefeatState, "_skipped", true);
            Assert.IsTrue(info.PlayedWinJingle);
            Assert.IsTrue(info.WasSkipped);
        }

        [Test]
        public void BossDeathPhase2Data_DefaultValuesSkillsPairsAndGuards_MatchArchitectureAndGddSpec()
        {
            BossDeathPhase2Data data = ScriptableObject.CreateInstance<BossDeathPhase2Data>();
            _createdObjects.Add(data);

            Assert.AreEqual("death-phase-2", data.PhaseId);
            Assert.AreEqual("DEATH, STORM-CROWNED", data.DisplayName);
            Assert.AreEqual("Tử Thần — Lôi Thực", data.SubtitleVi);
            Assert.AreEqual(1750, data.MaxHealth);
            Assert.AreEqual(0f, data.InvulnerabilityAfterHit, 1e-5f);
            Assert.AreEqual(0.45f, data.Stage2BHpThresholdRatio, 1e-5f);
            Assert.AreEqual(2, data.BetweenPhaseFlaskRefill);
            Assert.AreEqual(0.30f, data.BetweenPhaseHealRatio, 1e-5f);
            Assert.AreEqual(1.15f, data.Stage2ASpeedMultiplier, 1e-5f);
            Assert.AreEqual(1.32f, data.Stage2BSpeedMultiplier, 1e-5f);
            Assert.AreEqual(0.90f, data.BaseStunResist, 1e-5f);
            Assert.AreEqual(1, data.DiminishingStartHit);
            Assert.AreEqual(3, data.DiminishingImmuneHit);
            Assert.AreEqual(10f, data.DiminishingWindowSeconds, 1e-5f);
            Assert.AreEqual(5, data.StormChargeRequiredForUlt);
            Assert.AreEqual(0.40f, data.RhythmPairChanceStage2B, 1e-5f);
            Assert.AreEqual(0.38f, data.RhythmPairBreathGapSeconds, 1e-5f);
            Assert.AreEqual(0.60f, data.ExhaustionLockMinSeconds, 1e-5f);
            Assert.AreEqual(0.75f, data.ExhaustionLockMaxSeconds, 1e-5f);
            Assert.AreEqual(1.60f, data.OverheatDurationSeconds, 1e-5f);
            Assert.AreEqual(1.25f, data.OverheatDamageMultiplier, 1e-5f);
            Assert.AreEqual(48, data.UltMaxSingleHitDamage);

            // All 6 skills mapped cleanly
            foreach (DeathPhase2SkillId skillId in Enum.GetValues(typeof(DeathPhase2SkillId)))
            {
                BossDeathPhase2Data.Phase2SkillConfig skill = data.GetSkill(skillId);
                Assert.IsNotNull(skill, $"Missing Phase2SkillConfig for {skillId}");
                Assert.AreEqual(skillId, skill.SkillId);
                Assert.Greater(skill.Damage, 0);
                Assert.LessOrEqual(data.GetScaledDamage(skill), data.UltMaxSingleHitDamage,
                    $"Skill {skillId} scaled damage must never exceed UltMaxSingleHitDamage (zero 1-shots).");
            }

            Assert.AreEqual(28, data.GuillotineDive.Damage);
            Assert.AreEqual(26, data.SpireLattice.Damage);
            Assert.AreEqual(24, data.BlinkReap.Damage);
            Assert.AreEqual(22, data.CrossRend.Damage);
            Assert.AreEqual(32, data.VoltaicLance.Damage);
            Assert.AreEqual(48, data.EclipseJudgement.Damage);
            Assert.AreEqual(0, data.EclipseJudgement.SelectionWeight);

            // 3 canonical Stage 2B Rhythm Pairs with safe breath >= 0.35s (> 0.37s roll CD consideration)
            Assert.AreEqual(3, data.RhythmPairs.Count);
            AssertPair(data.GetRhythmPair(RhythmPairId.SpireToLance),
                DeathPhase2SkillId.P2_02_SpireLattice, DeathPhase2SkillId.P2_05_VoltaicLance);
            AssertPair(data.GetRhythmPair(RhythmPairId.CrossToBlink),
                DeathPhase2SkillId.P2_04_CrossRend, DeathPhase2SkillId.P2_03_BlinkReap);
            AssertPair(data.GetRhythmPair(RhythmPairId.BlinkToGuillotine),
                DeathPhase2SkillId.P2_03_BlinkReap, DeathPhase2SkillId.P2_01_GuillotineDive);

            // Audio & VFX blocks + clean localized victory strings
            Assert.IsNotNull(data.Audio);
            Assert.IsNotNull(data.Vfx);
            Assert.IsFalse(string.IsNullOrWhiteSpace(data.VictoryHeading));
            Assert.IsFalse(data.VictoryDescription.Contains("Phase 1") || data.VictoryDescription.Contains("Phase 2"));

            // Negative controls
            Assert.IsNull(data.GetSkill((DeathPhase2SkillId)999));
            Assert.IsNull(data.GetSkill(DeathPhase2Action.None));
            Assert.IsNull(data.GetRhythmPair(RhythmPairId.None));
            Assert.AreEqual(0, data.GetScaledDamage(null));
            Assert.AreEqual(0, data.GetScaledDamage(0));

            // Static invariant guard: zero BypassInvulnerability/BypassDamageFilter in Phase 2 scripts
            string scriptsRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "_Project", "Features", "BossDeath", "Scripts"));
            string phase2DataSource = File.ReadAllText(Path.Combine(scriptsRoot, "Data", "BossDeathPhase2Data.cs"));
            Assert.IsFalse(phase2DataSource.Contains("BypassInvulnerability"));
            Assert.IsFalse(phase2DataSource.Contains("BypassDamageFilter"));
        }

        private static void AssertPair(
            BossDeathPhase2Data.RhythmPairEntry entry,
            DeathPhase2SkillId expectedFirst,
            DeathPhase2SkillId expectedFollowUp)
        {
            Assert.IsNotNull(entry);
            Assert.AreEqual(expectedFirst, entry.FirstSkill);
            Assert.AreEqual(expectedFollowUp, entry.FollowUpSkill);
            Assert.GreaterOrEqual(entry.BreathGapSeconds, 0.35f);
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
