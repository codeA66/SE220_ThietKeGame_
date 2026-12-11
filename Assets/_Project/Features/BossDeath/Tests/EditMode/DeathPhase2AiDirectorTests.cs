using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DeadCells.BossDeath.Tests
{
    public sealed class DeathPhase2AiDirectorTests
    {
        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_created[i]);
                }
            }

            _created.Clear();
        }

        private BossDeathPhase2Data CreateData()
        {
            BossDeathPhase2Data data = ScriptableObject.CreateInstance<BossDeathPhase2Data>();
            _created.Add(data);
            return data;
        }

        [Test]
        public void SeededGameRandom_ZeroSeedIsRemapped_AndSameSeedReplaysIdentically()
        {
            var zeroRng = new SeededGameRandom(0u);
            Assert.AreEqual(SeededGameRandom.DefaultSeed, zeroRng.State);

            BossDeathPhase2Data data = CreateData();
            var dirA = new DeathPhase2AiDirector(data, new SeededGameRandom(42u));
            var dirB = new DeathPhase2AiDirector(data, new SeededGameRandom(42u));
            var ready = new float[6];

            for (int tick = 0; tick < 500; tick++)
            {
                float t = tick * 1.5f;
                float hx = ((tick % 5) - 2) * 5.0f;
                var snap = new AiPerceptionSnapshot(
                    currentTime: t,
                    bossPosition: new Vector2(0f, 3.2f),
                    heroPosition: new Vector2(hx, 0f),
                    arenaLeftX: -12.75f,
                    arenaRightX: 12.75f,
                    bossHpRatio: tick < 250 ? 0.80f : 0.35f,
                    stormCharge: tick % 5,
                    stage: tick < 250 ? DeathPhase2Stage.Stage2A : DeathPhase2Stage.Stage2B,
                    skillReadyAt: ready);

                AiDecision decA = dirA.ChooseNextDecision(in snap);
                AiDecision decB = dirB.ChooseNextDecision(in snap);

                Assert.AreEqual(decA.Action, decB.Action);
                Assert.AreEqual(decA.SkillId, decB.SkillId);
                Assert.AreEqual(decA.RhythmPair, decB.RhythmPair);
                Assert.AreEqual(decA.IsRhythmPairFirst, decB.IsRhythmPairFirst);
                Assert.AreEqual(decA.IsRhythmPairFollowUp, decB.IsRhythmPairFollowUp);
                Assert.AreEqual(decA.ShouldTriggerOverdriveScream, decB.ShouldTriggerOverdriveScream);
            }
        }

        [Test]
        public void Stage2A_TenThousandTicks_ZeroBackToBackRepeats_ZeroRhythmPairs_ZeroStalls()
        {
            BossDeathPhase2Data data = CreateData();
            var director = new DeathPhase2AiDirector(data, new SeededGameRandom(1337u));
            var ready = new float[6];
            var seen = new HashSet<DeathPhase2SkillId>();

            DeathPhase2SkillId? prevSkill = null;
            float simTime = 0f;

            for (int tick = 0; tick < 10000; tick++)
            {
                float heroX = ((tick % 11) - 5) * 2.2f;
                float bossX = ((tick % 7) - 3) * 2.5f;
                var snap = new AiPerceptionSnapshot(
                    currentTime: simTime,
                    bossPosition: new Vector2(bossX, 3.2f),
                    heroPosition: new Vector2(heroX, 0f),
                    arenaLeftX: -12.75f,
                    arenaRightX: 12.75f,
                    bossHpRatio: 0.75f,
                    stormCharge: 0,
                    stage: DeathPhase2Stage.Stage2A,
                    skillReadyAt: ready);

                AiDecision decision = director.ChooseNextDecision(in snap);
                Assert.AreNotEqual(DeathPhase2Action.None, decision.Action, $"Stall at tick {tick}");
                Assert.IsFalse(decision.IsRhythmPairFirst, "Stage 2A must not dispatch Rhythm Pairs.");
                Assert.IsFalse(decision.IsRhythmPairFollowUp, "Stage 2A must not dispatch Rhythm Pairs.");
                Assert.IsFalse(decision.ShouldTriggerOverdriveScream);

                if (prevSkill.HasValue)
                {
                    Assert.AreNotEqual(prevSkill.Value, decision.SkillId,
                        $"Back-to-back skill repeat detected at tick {tick}: {decision.SkillId}");
                }

                prevSkill = decision.SkillId;
                seen.Add(decision.SkillId);

                BossDeathPhase2Data.Phase2SkillConfig cfg = data.GetSkill(decision.SkillId);
                ready[(int)decision.SkillId] = simTime + cfg.CooldownSeconds * 0.5f;
                simTime += 1.25f;
            }

            Assert.IsTrue(seen.Contains(DeathPhase2SkillId.P2_01_GuillotineDive));
            Assert.IsTrue(seen.Contains(DeathPhase2SkillId.P2_02_SpireLattice));
            Assert.IsTrue(seen.Contains(DeathPhase2SkillId.P2_03_BlinkReap));
            Assert.IsTrue(seen.Contains(DeathPhase2SkillId.P2_04_CrossRend));
            Assert.IsTrue(seen.Contains(DeathPhase2SkillId.P2_05_VoltaicLance));
        }

        [Test]
        public void Stage2B_TenThousandTicks_EnforcesRhythmPairSafety_BreathGap_AndNoConsecutivePairs()
        {
            BossDeathPhase2Data data = CreateData();
            var director = new DeathPhase2AiDirector(data, new SeededGameRandom(9001u));
            var ready = new float[6];

            int pairStartCount = 0;
            int pairFollowUpCount = 0;
            bool previousActionWasPairEnd = false;
            DeathPhase2SkillId? prevSkill = null;
            float simTime = 0f;

            for (int tick = 0; tick < 10000; tick++)
            {
                // Hero/Boss separated cleanly >= 4.0u on varied bands so all 3 canonical pairs get exercised
                float bossX = ((tick % 5) - 2) * 2.0f;
                float offset = (tick % 3 == 0) ? 4.2f : ((tick % 3 == 1) ? 7.5f : 11.0f);
                float heroX = Mathf.Clamp(bossX + ((tick % 2 == 0) ? offset : -offset), -12f, 12f);

                var snap = new AiPerceptionSnapshot(
                    currentTime: simTime,
                    bossPosition: new Vector2(bossX, 3.0f),
                    heroPosition: new Vector2(heroX, 0f),
                    arenaLeftX: -12.75f,
                    arenaRightX: 12.75f,
                    bossHpRatio: 0.30f,
                    stormCharge: 0,
                    stage: DeathPhase2Stage.Stage2B,
                    skillReadyAt: ready);

                AiDecision decision = director.ChooseNextDecision(in snap);
                Assert.AreNotEqual(DeathPhase2Action.None, decision.Action, $"Stall at tick {tick}");

                if (prevSkill.HasValue)
                {
                    Assert.AreNotEqual(prevSkill.Value, decision.SkillId,
                        $"Back-to-back skill repeat in Stage 2B at tick {tick}: {decision.SkillId}");
                }

                prevSkill = decision.SkillId;

                if (decision.IsRhythmPairFirst)
                {
                    Assert.IsFalse(previousActionWasPairEnd, $"Consecutive Rhythm Pairs started at tick {tick}");
                    Assert.GreaterOrEqual(decision.RequiredBreathGapSeconds, 0.35f);
                    pairStartCount++;
                    previousActionWasPairEnd = false;
                }
                else if (decision.IsRhythmPairFollowUp)
                {
                    Assert.IsTrue(decision.GrantsFollowUpSuperArmor);
                    Assert.GreaterOrEqual(decision.RequiredBreathGapSeconds, 0.35f,
                        "Breath gap must exceed Player 0.37s Roll CD baseline (>= 0.35s invariant).");
                    Assert.GreaterOrEqual(decision.PostActionExhaustionLockSeconds, data.ExhaustionLockMinSeconds - 1e-4f);
                    Assert.LessOrEqual(decision.PostActionExhaustionLockSeconds, data.ExhaustionLockMaxSeconds + 1e-4f);
                    pairFollowUpCount++;
                    previousActionWasPairEnd = true;
                }
                else
                {
                    previousActionWasPairEnd = false;
                }

                BossDeathPhase2Data.Phase2SkillConfig cfg = data.GetSkill(decision.SkillId);
                ready[(int)decision.SkillId] = simTime + cfg.CooldownSeconds * 0.4f;
                simTime += 1.4f;
            }

            Assert.Greater(pairStartCount, 500, "Stage 2B should schedule a healthy volume of Rhythm Pairs across 10k ticks.");
            Assert.AreEqual(pairStartCount, pairFollowUpCount, "Every Rhythm Pair first move must resolve to exactly 1 follow-up.");
        }

        [Test]
        public void RangeBands_AndEmptyBandFallback_NeverStall()
        {
            BossDeathPhase2Data data = CreateData();
            var director = new DeathPhase2AiDirector(data, new SeededGameRandom(77u));

            // Point-blank distance 1.5u: only P2_01, P2_02, P2_03 are in-band; put those 3 on cooldown.
            // Negative control fails if director stalls with Action.None instead of falling back to ready out-of-band skills.
            var ready = new float[6];
            ready[(int)DeathPhase2SkillId.P2_01_GuillotineDive] = 999f;
            ready[(int)DeathPhase2SkillId.P2_02_SpireLattice] = 999f;
            ready[(int)DeathPhase2SkillId.P2_03_BlinkReap] = 999f;

            var snap = new AiPerceptionSnapshot(
                currentTime: 10f,
                bossPosition: new Vector2(0f, 1.5f),
                heroPosition: new Vector2(0f, 0f),
                arenaLeftX: -12.75f,
                arenaRightX: 12.75f,
                bossHpRatio: 0.80f,
                stormCharge: 0,
                stage: DeathPhase2Stage.Stage2A,
                skillReadyAt: ready);

            AiDecision fallbackDecision = director.ChooseNextDecision(in snap);
            Assert.IsTrue(
                fallbackDecision.SkillId == DeathPhase2SkillId.P2_04_CrossRend ||
                fallbackDecision.SkillId == DeathPhase2SkillId.P2_05_VoltaicLance,
                $"Expected out-of-band fallback skill when all close skills are on CD, got {fallbackDecision.SkillId}");

            // Even if ALL 5 skills are somehow on cooldown, director still selects earliest ready skill and never stalls.
            for (int i = 0; i < ready.Length; i++)
            {
                ready[i] = 100f + i * 5f;
            }
            ready[(int)DeathPhase2SkillId.P2_03_BlinkReap] = 12f;

            AiDecision earliestDecision = director.ChooseNextDecision(in snap);
            Assert.AreEqual(DeathPhase2SkillId.P2_03_BlinkReap, earliestDecision.SkillId);
        }

        [Test]
        public void CornerGuard_BoostsBlinkReapAndGuillotineShare_WhenPinnedNearWall()
        {
            BossDeathPhase2Data data = CreateData();
            var centerDirector = new DeathPhase2AiDirector(data, new SeededGameRandom(555u));
            var cornerDirector = new DeathPhase2AiDirector(data, new SeededGameRandom(555u));
            var ready = new float[6];

            int centerEscapePicks = 0;
            int cornerEscapePicks = 0;

            for (int i = 0; i < 600; i++)
            {
                // Mid distance ~5.0u in both setups so candidate availability is identical
                var centerSnap = new AiPerceptionSnapshot(
                    currentTime: i * 1f,
                    bossPosition: new Vector2(0f, 3.0f),
                    heroPosition: new Vector2(5.0f, 0f),
                    arenaLeftX: -12.75f,
                    arenaRightX: 12.75f,
                    bossHpRatio: 0.70f,
                    stormCharge: 0,
                    stage: DeathPhase2Stage.Stage2A,
                    skillReadyAt: ready);

                var cornerSnap = new AiPerceptionSnapshot(
                    currentTime: i * 1f,
                    bossPosition: new Vector2(-11.5f, 3.0f), // Within 2.0u of ArenaLeftX (-12.75f)
                    heroPosition: new Vector2(-6.5f, 0f),  // Hero pressing inward from right
                    arenaLeftX: -12.75f,
                    arenaRightX: 12.75f,
                    bossHpRatio: 0.70f,
                    stormCharge: 0,
                    stage: DeathPhase2Stage.Stage2A,
                    skillReadyAt: ready);

                AiDecision centerDec = centerDirector.ChooseNextDecision(in centerSnap);
                AiDecision cornerDec = cornerDirector.ChooseNextDecision(in cornerSnap);

                if (centerDec.SkillId == DeathPhase2SkillId.P2_01_GuillotineDive ||
                    centerDec.SkillId == DeathPhase2SkillId.P2_03_BlinkReap)
                {
                    centerEscapePicks++;
                }

                if (cornerDec.SkillId == DeathPhase2SkillId.P2_01_GuillotineDive ||
                    cornerDec.SkillId == DeathPhase2SkillId.P2_03_BlinkReap)
                {
                    cornerEscapePicks++;
                }
            }

            Assert.Greater(cornerEscapePicks, centerEscapePicks,
                $"Expected corner guard to boost P2_01/P2_03 selection rate (corner={cornerEscapePicks}, center={centerEscapePicks}).");
        }

        [Test]
        public void StormChargeAndOverdriveScream_RespectCooldownsAndChargeLock()
        {
            BossDeathPhase2Data data = CreateData();
            var director = new DeathPhase2AiDirector(data, new SeededGameRandom(88u));
            var ready = new float[6];

            // HP <= 45% while charging skill MUST defer Overdrive Scream
            var chargingSnap = new AiPerceptionSnapshot(
                currentTime: 5f,
                bossPosition: new Vector2(0f, 3f),
                heroPosition: new Vector2(4f, 0f),
                arenaLeftX: -12.75f,
                arenaRightX: 12.75f,
                bossHpRatio: 0.44f,
                stormCharge: 0,
                stage: DeathPhase2Stage.Stage2A,
                isChargingSkill: true,
                skillReadyAt: ready);

            AiDecision deferredDec = director.ChooseNextDecision(in chargingSnap);
            Assert.IsFalse(deferredDec.ShouldTriggerOverdriveScream);
            Assert.IsFalse(director.Stage2BEntered);

            // Once skill charge finishes, Overdrive Scream triggers strictly once
            var readyScreamSnap = new AiPerceptionSnapshot(
                currentTime: 6f,
                bossPosition: new Vector2(0f, 3f),
                heroPosition: new Vector2(4f, 0f),
                arenaLeftX: -12.75f,
                arenaRightX: 12.75f,
                bossHpRatio: 0.44f,
                stormCharge: 5,
                stage: DeathPhase2Stage.Stage2A,
                isChargingSkill: false,
                skillReadyAt: ready);

            AiDecision screamDec = director.ChooseNextDecision(in readyScreamSnap);
            Assert.IsTrue(screamDec.ShouldTriggerOverdriveScream);
            Assert.AreEqual(DeathPhase2Action.None, screamDec.Action);
            Assert.IsTrue(director.Stage2BEntered);

            // Next idle decision with StormCharge == 5 dispatches P2_ULT when ready
            AiDecision ultDec = director.ChooseNextDecision(in readyScreamSnap);
            Assert.AreEqual(DeathPhase2SkillId.P2_ULT_EclipseJudgement, ultDec.SkillId);
            Assert.AreEqual(DeathPhase2Action.EclipseJudgement, ultDec.Action);
            Assert.IsTrue(ultDec.ConsumesStormChargeForUlt);

            // If P2_ULT is on cooldown even at 5+ charge, dispatches a normal skill instead of stalling
            ready[(int)DeathPhase2SkillId.P2_ULT_EclipseJudgement] = 30f;
            AiDecision nonUltDec = director.ChooseNextDecision(in readyScreamSnap);
            Assert.AreNotEqual(DeathPhase2SkillId.P2_ULT_EclipseJudgement, nonUltDec.SkillId);
            Assert.AreNotEqual(DeathPhase2Action.None, nonUltDec.Action);
        }

        [Test]
        public void StunDiminishingReturns_TenSecondWindowDoesNotExtendOnThirdHit_AndAirStompCancelsPendingPair()
        {
            BossDeathPhase2Data data = CreateData();
            var director = new DeathPhase2AiDirector(data, new SeededGameRandom(321u));

            // Blocked during Super-Armor or Cutscene
            Assert.AreEqual(0f, director.EvaluateStunDuration(1.0f, 10f, hasSuperArmor: true, isCinematicActive: false), 1e-5f);
            Assert.AreEqual(0f, director.EvaluateStunDuration(1.0f, 10f, hasSuperArmor: false, isCinematicActive: true), 1e-5f);
            Assert.AreEqual(0, director.StunHitCount);

            // Hit 1 at t=10.0s -> 1.0 * (1 - 0.90) * 1.0 = 0.10s, window expires at 20.0s
            float stun1 = director.EvaluateStunDuration(1.0f, 10.0f, hasSuperArmor: false, isCinematicActive: false);
            Assert.AreEqual(0.10f, stun1, 1e-5f);
            Assert.AreEqual(20.0f, director.StunWindowExpiresAt, 1e-5f);

            // Hit 2 at t=12.0s -> 1.0 * 0.10 * 0.5 = 0.05s
            float stun2 = director.EvaluateStunDuration(1.0f, 12.0f, hasSuperArmor: false, isCinematicActive: false);
            Assert.AreEqual(0.05f, stun2, 1e-5f);
            Assert.AreEqual(20.0f, director.StunWindowExpiresAt, 1e-5f);

            // Hit 3 at t=18.5s -> immune (0.0s) AND MUST NOT extend 20.0s expiry window!
            float stun3 = director.EvaluateStunDuration(1.0f, 18.5f, hasSuperArmor: false, isCinematicActive: false);
            Assert.AreEqual(0f, stun3, 1e-5f);
            Assert.AreEqual(20.0f, director.StunWindowExpiresAt, 1e-5f,
                "3rd stun inside 10s window must NOT extend or reset window expiration.");

            // Negative control: at t=20.05s (< 10s since hit 3 at 18.5s, > 10s since hit 1 at 10.0s), DR MUST reset to 1.0x!
            float stunAfterWindow = director.EvaluateStunDuration(1.0f, 20.05f, hasSuperArmor: false, isCinematicActive: false);
            Assert.AreEqual(0.10f, stunAfterWindow, 1e-5f);
            Assert.AreEqual(1, director.StunHitCount);
            Assert.AreEqual(30.05f, director.StunWindowExpiresAt, 1e-5f);

            // Air Stomp interrupt clears queued Rhythm Pair follow-up cleanly
            var pairDirector = new DeathPhase2AiDirector(data, new SeededGameRandom(1u));
            pairDirector.SetStage2BEntered(true);
            var ready = new float[6];
            bool sawPendingPair = false;
            for (int i = 0; i < 64; i++)
            {
                var snap = new AiPerceptionSnapshot(
                    currentTime: i * 1f,
                    bossPosition: new Vector2(0f, 3.0f),
                    heroPosition: new Vector2(5.5f, 0f),
                    arenaLeftX: -12.75f,
                    arenaRightX: 12.75f,
                    bossHpRatio: 0.30f,
                    stormCharge: 0,
                    stage: DeathPhase2Stage.Stage2B,
                    skillReadyAt: ready);

                AiDecision dec = pairDirector.ChooseNextDecision(in snap);
                if (dec.IsRhythmPairFirst)
                {
                    sawPendingPair = true;
                    Assert.IsTrue(pairDirector.HasPendingFollowUp);
                    float stagger = pairDirector.EvaluateStunDuration(
                        rawStunSeconds: 1.0f,
                        currentTime: 50f,
                        hasSuperArmor: false,
                        isCinematicActive: false,
                        isAirStompInterruptOnNonSuperArmorCharge: true);
                    Assert.AreEqual(data.AirStompInterruptStaggerSeconds, stagger, 1e-5f);
                    Assert.IsFalse(pairDirector.HasPendingFollowUp,
                        "Air Stomp interrupt must cancel any pending Rhythm Pair follow-up.");
                    break;
                }
            }

            Assert.IsTrue(sawPendingPair);
        }

        [Test]
        public void ChooseNextDecision_SteadyStateLoop_AllocatesZeroHeapBytes()
        {
            BossDeathPhase2Data data = CreateData();
            var director = new DeathPhase2AiDirector(data, new SeededGameRandom(42u));
            var ready = new float[6];
            var snap = new AiPerceptionSnapshot(
                currentTime: 0f,
                bossPosition: new Vector2(0f, 3f),
                heroPosition: new Vector2(5f, 0f),
                arenaLeftX: -12.75f,
                arenaRightX: 12.75f,
                bossHpRatio: 0.35f,
                stormCharge: 0,
                stage: DeathPhase2Stage.Stage2B,
                skillReadyAt: ready);

            // Warmup JIT & recent history buffers
            for (int i = 0; i < 32; i++)
            {
                director.ChooseNextDecision(in snap);
            }

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                director.ChooseNextDecision(in snap);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;

            Assert.AreEqual(0L, allocated, $"Expected 0 B steady-state GC allocation across 1,000 ticks, saw {allocated} B.");
        }

        [Test]
        public void AntiRepeat_WhenOnlyOneReadySkillIsInRangeBand_FallsBackInsteadOfRepeating()
        {
            BossDeathPhase2Data data = CreateData();
            var director = new DeathPhase2AiDirector(data, new SeededGameRandom(2026u));
            var ready = new float[6];

            // Distance 24.0u: only P2_02_SpireLattice ([0, 25.5]) is strictly in-band even though all 5 skills are ready.
            DeathPhase2SkillId? prevSkill = null;
            for (int tick = 0; tick < 200; tick++)
            {
                var snap = new AiPerceptionSnapshot(
                    currentTime: tick * 2f,
                    bossPosition: new Vector2(-12.0f, 3.0f),
                    heroPosition: new Vector2(12.0f, 0f),
                    arenaLeftX: -12.75f,
                    arenaRightX: 12.75f,
                    bossHpRatio: 0.80f,
                    stormCharge: 0,
                    stage: DeathPhase2Stage.Stage2A,
                    skillReadyAt: ready);

                AiDecision decision = director.ChooseNextDecision(in snap);
                if (prevSkill.HasValue)
                {
                    Assert.AreNotEqual(prevSkill.Value, decision.SkillId,
                        $"Must broaden candidates when only 1 ready skill is in-band (tick {tick}, skill {decision.SkillId}).");
                }

                prevSkill = decision.SkillId;
            }
        }

        [Test]
        public void SampleSoloAiLockSeconds_AndReset_RespectConfiguredRangesAndClearState()
        {
            BossDeathPhase2Data data = CreateData();
            var director = new DeathPhase2AiDirector(data, new SeededGameRandom(123u));

            for (int i = 0; i < 40; i++)
            {
                float lock2A = director.SampleSoloAiLockSeconds(DeathPhase2Stage.Stage2A);
                Assert.GreaterOrEqual(lock2A, data.Stage2AAiLockRange.x - 1e-5f);
                Assert.LessOrEqual(lock2A, data.Stage2AAiLockRange.y + 1e-5f);

                float lock2B = director.SampleSoloAiLockSeconds(DeathPhase2Stage.Stage2B);
                Assert.GreaterOrEqual(lock2B, data.Stage2BAiLockRange.x - 1e-5f);
                Assert.LessOrEqual(lock2B, data.Stage2BAiLockRange.y + 1e-5f);
            }

            director.SetStage2BEntered(true);
            director.EvaluateStunDuration(1.0f, 5.0f, hasSuperArmor: false, isCinematicActive: false);
            var snap = new AiPerceptionSnapshot(
                currentTime: 6.0f,
                bossPosition: new Vector2(0f, 3.0f),
                heroPosition: new Vector2(5.5f, 0f),
                arenaLeftX: -12.75f,
                arenaRightX: 12.75f,
                bossHpRatio: 0.30f,
                stormCharge: 0,
                stage: DeathPhase2Stage.Stage2B);
            director.ChooseNextDecision(in snap);
            Assert.Greater(director.RecentHistoryCount, 0);
            Assert.Greater(director.StunHitCount, 0);

            director.Reset();
            Assert.IsFalse(director.Stage2BEntered);
            Assert.IsFalse(director.HasPendingFollowUp);
            Assert.IsFalse(director.LastTurnWasRhythmPair);
            Assert.AreEqual(0, director.RecentHistoryCount);
            Assert.AreEqual(0, director.StunHitCount);
        }
    }
}
