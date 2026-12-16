using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using DeadCells.Combat;
using NUnit.Framework;
using UnityEditor;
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
            Assert.AreEqual(2300, data.MaxHealth);
            Assert.AreEqual(0f, data.InvulnerabilityAfterHit, 1e-5f);
            Assert.AreEqual(0.45f, data.Stage2BHpThresholdRatio, 1e-5f);
            Assert.AreEqual(1, data.BetweenPhaseFlaskRefill);
            Assert.AreEqual(0.20f, data.BetweenPhaseHealRatio, 1e-5f);
            Assert.AreEqual(1.24f, data.Stage2ASpeedMultiplier, 1e-5f);
            Assert.AreEqual(1.44f, data.Stage2BSpeedMultiplier, 1e-5f);
            Assert.AreEqual(0.90f, data.BaseStunResist, 1e-5f);
            Assert.AreEqual(1, data.DiminishingStartHit);
            Assert.AreEqual(3, data.DiminishingImmuneHit);
            Assert.AreEqual(10f, data.DiminishingWindowSeconds, 1e-5f);
            Assert.AreEqual(5, data.StormChargeRequiredForUlt);
            Assert.AreEqual(0.75f, data.RhythmPairChanceStage2B, 1e-5f);
            Assert.AreEqual(0.22f, data.RhythmPairBreathGapSeconds, 1e-5f);
            Assert.AreEqual(0.20f, data.ExhaustionLockMinSeconds, 1e-5f);
            Assert.AreEqual(0.30f, data.ExhaustionLockMaxSeconds, 1e-5f);
            Assert.AreEqual(0.85f, data.OverheatDurationSeconds, 1e-5f);
            Assert.AreEqual(1.25f, data.OverheatDamageMultiplier, 1e-5f);
            Assert.AreEqual(54, data.UltMaxSingleHitDamage);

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

            Assert.AreEqual(34, data.GuillotineDive.Damage);
            Assert.AreEqual(32, data.SpireLattice.Damage);
            Assert.AreEqual(30, data.BlinkReap.Damage);
            Assert.AreEqual(28, data.CrossRend.Damage);
            Assert.AreEqual(38, data.VoltaicLance.Damage);
            Assert.AreEqual(54, data.EclipseJudgement.Damage);
            Assert.AreEqual(0, data.EclipseJudgement.SelectionWeight);

            // 3 canonical Stage 2B Rhythm Pairs with safe breath >= 0.38s (> 0.37s roll CD consideration)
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

        [Test]
        public void Phase2Integrity_AsmdefLocked_ZeroBilinearOrShaderFindInPhase2_StormArcRestored_AnimBridgeAndManifestSynced()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string scriptsRoot = Path.Combine(projectRoot, "Assets", "_Project", "Features", "BossDeath", "Scripts");

            // 1. Strict 9-reference lock on BossDeath.asmdef
            string asmdefPath = Path.Combine(scriptsRoot, "BossDeath.asmdef");
            AsmdefManifest bossManifest = JsonUtility.FromJson<AsmdefManifest>(File.ReadAllText(asmdefPath));
            Assert.IsNotNull(bossManifest);
            Assert.AreEqual(9, bossManifest.References.Length, "BossDeath.asmdef must remain strictly locked at 9 references.");
            CollectionAssert.AreEquivalent(ExpectedBossDeathReferences, bossManifest.References);

            // 2. Zero FilterMode.Bilinear or Shader.Find("Sprites/Default") in BossDeath/Scripts/Phase2/** and Sequences/**
            string[] scopedDirs =
            {
                Path.Combine(scriptsRoot, "Phase2"),
                Path.Combine(scriptsRoot, "Sequences")
            };
            int scannedFiles = 0;
            for (int d = 0; d < scopedDirs.Length; d++)
            {
                Assert.IsTrue(Directory.Exists(scopedDirs[d]), $"Missing Phase 2 scripts dir: {scopedDirs[d]}");
                string[] csFiles = Directory.GetFiles(scopedDirs[d], "*.cs", SearchOption.AllDirectories);
                for (int f = 0; f < csFiles.Length; f++)
                {
                    scannedFiles++;
                    string src = File.ReadAllText(csFiles[f]);
                    Assert.IsFalse(src.Contains("FilterMode.Bilinear"),
                        $"Forbidden FilterMode.Bilinear found in {csFiles[f]}");
                    Assert.IsFalse(src.Contains("Shader.Find(\"Sprites/Default\")"),
                        $"Forbidden Shader.Find(\"Sprites/Default\") found in {csFiles[f]}");
                }
            }
            Assert.GreaterOrEqual(scannedFiles, 14, "Expected Phase2 + Sequences C# scripts to be audited.");

            // 3. SkyLightningPillarEntity restores StormLightningArc2D (LightningArcMaterial) on BoltLineRenderer
            Shader arcShader = Shader.Find("DeadCells/StormLightningArc2D") ?? Shader.Find("Hidden/InternalErrorShader");
            Shader addShader = Shader.Find("DeadCells/EmissiveHdr2D") ?? Shader.Find("Hidden/InternalErrorShader");
            Assert.IsNotNull(arcShader, "Missing DeadCells/StormLightningArc2D shader.");
            Material arcMat = new Material(arcShader);
            Material addMat = new Material(addShader);
            _createdObjects.Add(arcMat);
            _createdObjects.Add(addMat);

            BossDeathPhase2Data testData = ScriptableObject.CreateInstance<BossDeathPhase2Data>();
            _createdObjects.Add(testData);
            BossDeathPlayerTestHarness.SetPrivateField(testData.Vfx, "_lightningArcMaterial", arcMat);
            BossDeathPlayerTestHarness.SetPrivateField(testData.Vfx, "_additiveMaterial", addMat);

            var pools = new BossSubEntityPools();
            try
            {
                pools.ConfigureRuntimeServices(testData);
                pools.Prewarm(null);
                SkyLightningPillarEntity pillar = pools.RentLightningPillar();
                pillar.Activate(new Vector2(2f, 0f), 2.2f, 15f, 0.15f, 0.22f, 26, 1 << 7);
                pools.TickAll(0.18f);
                Assert.IsNotNull(pillar.BoltLineRenderer);
                Assert.AreSame(arcMat, pillar.BoltLineRenderer.sharedMaterial,
                    "SkyLightningPillarEntity.BoltLineRenderer must bind LightningArcMaterial (StormLightningArc2D).");
            }
            finally
            {
                pools.Dispose();
            }

            // 4. DeathAnimatorBridge RecoveryClipNames has all 5 p2_* recovery clips & DefaultClipSpecs synced with 24 manifest clips
            FieldInfo recoveryField = typeof(DeathAnimatorBridge).GetField("RecoveryClipNames", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(recoveryField, "DeathAnimatorBridge.RecoveryClipNames missing.");
            var recoverySet = recoveryField.GetValue(null) as HashSet<string>;
            Assert.IsNotNull(recoverySet);
            string[] requiredP2RecoveryClips =
            {
                "p2_dive", "p2_spire", "p2_blink_reap", "p2_cross_rend", "p2_lance_strike"
            };
            for (int i = 0; i < requiredP2RecoveryClips.Length; i++)
            {
                Assert.IsTrue(recoverySet.Contains(requiredP2RecoveryClips[i]),
                    $"DeathAnimatorBridge.RecoveryClipNames missing '{requiredP2RecoveryClips[i]}'.");
            }

            string manifestPath = Path.Combine(projectRoot, "tools", "phase2_sprite_manifest.json");
            Assert.IsTrue(File.Exists(manifestPath), "Missing tools/phase2_sprite_manifest.json");
            string manifestJson = File.ReadAllText(manifestPath);
            MatchCollection clipMatches = Regex.Matches(manifestJson, @"""clipName""\s*:\s*""([^""]+)""");
            Assert.AreEqual(24, clipMatches.Count, "Expected exactly 24 clipName entries in phase2_sprite_manifest.json.");

            var bridgeProbe = new DeathAnimatorBridge(null, null);
            for (int i = 0; i < clipMatches.Count; i++)
            {
                string clipName = clipMatches[i].Groups[1].Value;
                bridgeProbe.PlayState(clipName, 1f);
                Assert.GreaterOrEqual(bridgeProbe.CurrentClipDurationSeconds, 0.10f,
                    $"DeathAnimatorBridge.DefaultClipSpecs missing or invalid duration for manifest clip '{clipName}'.");
            }

            // 5. Breath gap >= 0.22f across Director, default Data, and serialized BossDeathPhase2Data.asset (Round 2)
            Assert.GreaterOrEqual(DeathPhase2AiDirector.MinSafeRhythmBreathGapSeconds, 0.22f);
            Assert.GreaterOrEqual(testData.RhythmPairBreathGapSeconds, 0.22f);
            for (int i = 0; i < testData.RhythmPairs.Count; i++)
            {
                Assert.GreaterOrEqual(testData.RhythmPairs[i].BreathGapSeconds, 0.22f,
                    $"Default RhythmPair {testData.RhythmPairs[i].PairId} breath gap must be >= 0.22s.");
            }

            BossDeathPhase2Data assetData = AssetDatabase.LoadAssetAtPath<BossDeathPhase2Data>(
                "Assets/_Project/Features/BossDeath/Data/BossDeathPhase2Data.asset");
            Assert.IsNotNull(assetData, "Missing serialized BossDeathPhase2Data.asset.");
            Assert.AreEqual(3, assetData.RhythmPairs.Count);
            for (int i = 0; i < assetData.RhythmPairs.Count; i++)
            {
                Assert.GreaterOrEqual(assetData.RhythmPairs[i].BreathGapSeconds, 0.22f,
                    $"Serialized BossDeathPhase2Data.asset RhythmPair {assetData.RhythmPairs[i].PairId} breath gap must be >= 0.22s.");
            }

            // 6. Data/Pal_BossDeathP2_LUT.png flipped Unity UV pixel row order (y=0 Dormant cyan -> y=3 Stage2B plasma gold)
            string lutPath = Path.Combine(projectRoot, "Assets", "_Project", "Features", "BossDeath", "Data", "Pal_BossDeathP2_LUT.png");
            Assert.IsTrue(File.Exists(lutPath), "Missing flipped Assets/_Project/Features/BossDeath/Data/Pal_BossDeathP2_LUT.png.");
            var lutTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                Assert.IsTrue(lutTex.LoadImage(File.ReadAllBytes(lutPath)), "Failed to decode Pal_BossDeathP2_LUT.png.");
                Assert.AreEqual(256, lutTex.width);
                Assert.AreEqual(4, lutTex.height);
                Color32 row0DormantHi = lutTex.GetPixel(255, 0);
                Color32 row2Stage2AMid = lutTex.GetPixel(128, 2);
                Color32 row3Stage2BHi = lutTex.GetPixel(255, 3);
                Assert.Greater(row0DormantHi.b, row0DormantHi.r,
                    $"LUT Unity row 0 (Dormant) must have cyan highlight (B > R), got {row0DormantHi}.");
                Assert.Greater(row2Stage2AMid.r, 180,
                    $"LUT Unity row 2 (Stage 2A) must have crimson midtone, got {row2Stage2AMid}.");
                Assert.Greater(row3Stage2BHi.r, row3Stage2BHi.b,
                    $"LUT Unity row 3 (Stage 2B) must have warm plasma gold highlight (R > B), got {row3Stage2BHi}.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(lutTex);
            }
        }

        private static void AssertPair(
            BossDeathPhase2Data.RhythmPairEntry entry,
            DeathPhase2SkillId expectedFirst,
            DeathPhase2SkillId expectedFollowUp)
        {
            Assert.IsNotNull(entry);
            Assert.AreEqual(expectedFirst, entry.FirstSkill);
            Assert.AreEqual(expectedFollowUp, entry.FollowUpSkill);
            Assert.GreaterOrEqual(entry.BreathGapSeconds, 0.22f);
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
