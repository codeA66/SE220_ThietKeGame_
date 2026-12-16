using System;
using System.Collections.Generic;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using NUnit.Framework;
using UnityEngine;

namespace DeadCells.BossDeath.Tests
{
    public sealed class DeathPhase2ControllerStatesTests
    {
        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();
        private GameObject _root;
        private float _fakeNow;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("__DeathPhase2ControllerTests");
            _created.Add(_root);
            _fakeNow = 10f;
        }

        [TearDown]
        public void TearDown()
        {
            BossDamagePopup.ClearPoolForTests();
            if (_root != null)
            {
                foreach (DeathPhase2Controller p2 in _root.GetComponentsInChildren<DeathPhase2Controller>(true))
                {
                    p2?.Context?.Pools?.Dispose();
                }
            }

            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_created[i]);
                }
            }

            _created.Clear();
            Time.timeScale = 1f;
            Physics2D.SyncTransforms();
        }

        [Test]
        public void ControllerInit_Sets1750Hp_ZeroPostHitIFrames_AndRegistersAll11States()
        {
            DeathPhase2Controller boss = CreateController(out BossDeathPhase2Data data, out _);
            boss.BeginCombat();

            Assert.AreEqual("death-phase-2", boss.PhaseId);
            Assert.AreEqual("DEATH, STORM-CROWNED", boss.DisplayName);
            Assert.AreEqual(1750, boss.Health.Max);
            Assert.AreEqual(1750, boss.Health.Current);
            Assert.AreEqual(0f, data.InvulnerabilityAfterHit);

            Assert.IsNotNull(boss.DormantState);
            Assert.IsNotNull(boss.ActionSelectState);
            Assert.IsNotNull(boss.OverdriveScreamState);
            Assert.IsNotNull(boss.StunnedState);
            Assert.IsNotNull(boss.GuillotineDiveState);
            Assert.IsNotNull(boss.SpireLatticeState);
            Assert.IsNotNull(boss.BlinkReapState);
            Assert.IsNotNull(boss.CrossRendState);
            Assert.IsNotNull(boss.VoltaicLanceState);
            Assert.IsNotNull(boss.EclipseJudgementState);
            Assert.IsNotNull(boss.TrueDefeatState);
            Assert.IsInstanceOf<P2ActionSelectState>(boss.ActiveState);

            // Rapid back-to-back hits register cleanly with 0s post-hit i-frames
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(50, 1, 0f, 0f, false, _root)));
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(50, 1, 0f, 0f, false, _root)));
            Assert.AreEqual(1650, boss.Health.Current);
        }

        [Test]
        public void ActiveSkillsP2_01ThroughP2_05_ExecuteCleanly_AwardStormCharge_AndSpawnStormShards()
        {
            DeathPhase2Controller boss = CreateController(out _, out BossDeathPlayerTestHarness player);
            boss.BeginCombat();

            DeathPhase2Action[] skills =
            {
                DeathPhase2Action.GuillotineDive,
                DeathPhase2Action.SpireLattice,
                DeathPhase2Action.BlinkReap,
                DeathPhase2Action.CrossRend,
                DeathPhase2Action.VoltaicLance
            };

            for (int i = 0; i < skills.Length; i++)
            {
                int chargeBefore = boss.Context.StormCharge;
                Assert.IsTrue(boss.TryDispatchActionState(skills[i]), $"Failed to dispatch {skills[i]}");

                StepBossUntilState<P2ActionSelectState>(boss, maxSeconds: 5.0f, stepDt: 0.05f);

                Assert.IsInstanceOf<P2ActionSelectState>(boss.ActiveState, $"Skill {skills[i]} did not return to ActionSelect");
                Assert.AreEqual(Mathf.Min(5, chargeBefore + 1), boss.Context.StormCharge);
                Assert.GreaterOrEqual(boss.Context.Pools.ActiveStormShardCount, 1, $"Skill {skills[i]} should spawn a StormShard");
            }
        }

        [Test]
        public void Stage2BOverdriveScream_DefersDuringSkillCharge_Grants35Dr_Plus2Charge_AndNonDamagingPushback()
        {
            DeathPhase2Controller boss = CreateController(out _, out BossDeathPlayerTestHarness player);
            player.Controller.TeleportTo(new Vector2(0.0f, 0f), 1);
            boss.BeginCombat();
            boss.Context.Motor.SnapTo(new Vector2(-3.5f, 3.0f));

            int overdriveEvents = 0;
            boss.Context.OnOverdriveEntered += () => overdriveEvents++;

            // Enter charging state (P2_02 telegraph) and drop HP below 45% (1750 -> 780)
            Assert.IsTrue(boss.TryDispatchActionState(DeathPhase2Action.SpireLattice));
            Assert.IsTrue(boss.Context.IsChargingSkill);
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(970, 1, 0f, 0f, false, _root)));
            Assert.AreEqual(780, boss.Health.Current);

            // Must NOT interrupt active skill charge for Overdrive scream
            boss.Tick(0.05f);
            Assert.IsInstanceOf<P2SpireLatticeState>(boss.ActiveState);
            Assert.AreEqual(0, overdriveEvents);

            // Finish skill and advance past AI lock -> enters P2OverdriveScreamState cleanly
            StepBossUntilState<P2OverdriveScreamState>(boss, maxSeconds: 3.5f, stepDt: 0.05f);
            Assert.IsInstanceOf<P2OverdriveScreamState>(boss.ActiveState);
            Assert.AreEqual(1, overdriveEvents);
            Assert.AreEqual(DeathPhase2Stage.Stage2B, boss.Context.CurrentStage);

            // Scream grants +2 Storm Charge & non-damaging pushback without hurting Player
            Assert.AreEqual(100, player.Health.Current);
            Assert.GreaterOrEqual(Mathf.Abs(player.Controller.transform.position.x), 2.9f);
            Assert.GreaterOrEqual(boss.Context.StormCharge, 2);

            // 35% DR during Overdrive Scream: 100 raw dmg -> 65 effective dmg
            int hpBeforeDr = boss.Health.Current;
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(100, 1, 0f, 0f, false, _root)));
            Assert.AreEqual(hpBeforeDr - 65, boss.Health.Current);
        }

        [Test]
        public void EclipseJudgementUlt_HonorsPlayerDodgeFilter_CapsBeat3At48Dmg_AndApplies125xOverheatVulnerability()
        {
            DeathPhase2Controller boss = CreateController(out BossDeathPhase2Data data, out BossDeathPlayerTestHarness player);
            player.Controller.TeleportTo(new Vector2(0f, 0f), 1);
            boss.BeginCombat();

            var camGo = new GameObject("TestCam", typeof(Camera), typeof(CameraFollow2D));
            _created.Add(camGo);
            var cam = camGo.GetComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 7.0f;
            var camFollow = camGo.GetComponent<CameraFollow2D>();
            boss.ConfigureReferences(data, boss.Context.Bounds, player.Controller, cameraFollow: camFollow);
            boss.BeginCombat();

            boss.Context.SetStormCharge(5);
            Assert.IsTrue(boss.TryDispatchActionState(DeathPhase2Action.EclipseJudgement));
            Assert.IsInstanceOf<P2EclipseJudgementState>(boss.ActiveState);
            Assert.AreEqual(0, boss.Context.StormCharge);
            Assert.IsTrue(boss.Context.IsUltActive);
            Assert.AreEqual(1.12f, camFollow.CombatOrthoMultiplier, 1e-4f);

            // Negative control: 50% DR during Ult beats (100 raw -> 50 dmg)
            int hpBeforeUltHit = boss.Health.Current;
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(100, 1, 0f, 0f, false, _root)));
            Assert.AreEqual(hpBeforeUltHit - 50, boss.Health.Current);

            // Negative control: Player Dodge Roll DamageFilter vetoes ALL Ult beats (zero BypassInvulnerability)
            int playerHpBefore = player.Health.Current;
            player.Health.DamageFilter = _ => false;
            StepBossForSeconds(boss, 5.45f, stepDt: 0.05f);
            Assert.AreEqual(playerHpBefore, player.Health.Current, "All P2_ULT beats must honor Player DamageFilter (i-frames).");

            // Positive control: Unblocked player standing at center (0,0) during Beat 3 takes <= 48 damage (never 1-shot)
            player.Health.DamageFilter = null;
            boss.AbortAndCleanup();
            boss.PrepareForIntro();
            boss.BeginCombat();
            boss.Context.SetStormCharge(5);
            player.Health.RestoreFull();
            player.Controller.TeleportTo(new Vector2(0f, 0f), 1);
            Assert.IsTrue(boss.TryDispatchActionState(DeathPhase2Action.EclipseJudgement));
            // Advance past Beats 1-2 while dodging, then disable filter right before Beat 3 collapse at ~5.25s
            player.Health.DamageFilter = _ => false;
            StepBossForSeconds(boss, 4.45f, stepDt: 0.05f);
            player.Health.DamageFilter = null;
            StepBossForSeconds(boss, 1.00f, stepDt: 0.05f);
            Assert.AreEqual(52, player.Health.Current, "Unblocked center collapse must deal exact 48 dmg (100 -> 52).");

            // Advance into Overheat Exhaustion (~6.25s total) -> 1.25x vulnerability (100 -> 125 dmg)
            StepBossForSeconds(boss, 0.90f, stepDt: 0.05f);
            Assert.IsTrue(boss.Context.IsOverheatVulnerable);
            Assert.AreEqual(1.0f, camFollow.CombatOrthoMultiplier, 1e-4f);
            int hpBeforeOverheat = boss.Health.Current;
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(100, 1, 0f, 0f, false, _root)));
            Assert.AreEqual(hpBeforeOverheat - 125, boss.Health.Current);
        }

        [Test]
        public void AirStompInterrupt_ClearsPendingRhythmPair_WhileSuperArmorAnd3rdStunBlockStagger()
        {
            DeathPhase2Controller boss = CreateController(out _, out BossDeathPlayerTestHarness player);
            boss.BeginCombat();

            // Put Director into Stage 2B and queue a Rhythm Pair follow-up first
            boss.Context.CurrentStage = DeathPhase2Stage.Stage2B;
            boss.Context.Director.SetStage2BEntered(true);
            var pairDecision = new AiDecision(
                action: DeathPhase2Action.SpireLattice,
                skillId: DeathPhase2SkillId.P2_02_SpireLattice,
                rhythmPair: RhythmPairId.SpireToLance,
                isRhythmPairFirst: true,
                requiredBreathGapSeconds: 0.38f);
            boss.TryDispatchDecision(in pairDecision);
            Assert.IsTrue(boss.Context.IsChargingSkill);
            Assert.IsFalse(boss.HasSuperArmor);

            // Simulate Air Stomp during non-Super-Armor charge -> 0.45s stagger & returns to P2StunnedState
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(20, 0, 0f, 1.0f, false, player.PlayerGo, isStomp: true)));
            Assert.IsInstanceOf<P2StunnedState>(boss.ActiveState);

            // Super-Armor during Voltaic Lance dash blocks stun completely
            StepBossForSeconds(boss, 0.60f, stepDt: 0.05f);
            Assert.IsTrue(boss.TryDispatchActionState(DeathPhase2Action.VoltaicLance));
            StepBossForSeconds(boss, 0.75f, stepDt: 0.05f); // past 0.70s telegraph into active Super-Armor dash
            Assert.IsTrue(boss.HasSuperArmor);
            Assert.AreEqual(0f, boss.TryApplyStun(1.0f, isAirStomp: true), 1e-5f);
            Assert.IsInstanceOf<P2VoltaicLanceState>(boss.ActiveState);

            // 10s Stun Diminishing Returns: Hit 1 = 1.0x, Hit 2 = 0.5x, Hit 3 = 0.0x immune
            boss.Context.Director.Reset();
            StepBossForSeconds(boss, 2.0f, stepDt: 0.1f);
            Assert.IsInstanceOf<P2ActionSelectState>(boss.ActiveState);
            Assert.AreEqual(0.10f, boss.TryApplyStun(1.0f), 1e-4f);
            StepBossForSeconds(boss, 0.30f, stepDt: 0.05f);
            Assert.AreEqual(0.05f, boss.TryApplyStun(1.0f), 1e-4f);
            StepBossForSeconds(boss, 0.30f, stepDt: 0.05f);
            Assert.AreEqual(0f, boss.TryApplyStun(1.0f), 1e-5f);
        }

        [Test]
        public void LethalInterceptor_ClampsTo1_FiresPhaseCompletedStrictlyOnce_AndAbortCleanupReleasesPools()
        {
            DeathPhase2Controller boss = CreateController(out _, out _);
            boss.BeginCombat();
            boss.Context.Pools.RentStormShard()?.Activate(new Vector2(-2f, 2f));
            Assert.AreEqual(1, boss.Context.Pools.ActiveStormShardCount);

            int diedCount = 0;
            int completedCount = 0;
            boss.Health.Died += _ => diedCount++;
            boss.PhaseCompleted += _ => completedCount++;

            // Overkill lethal hit clamps HP to 1, raises PhaseCompleted once, suppresses Died, and releases all pools
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(5000, 1, 0f, 0f, true, _root)));
            Assert.AreEqual(1, boss.Health.Current);
            Assert.AreEqual(0, diedCount);
            Assert.AreEqual(1, completedCount);
            Assert.IsTrue(boss.IsPhaseCompleted);
            Assert.AreEqual(0, boss.Context.Pools.ActiveStormShardCount);

            // Duplicate lethal hits (normal and bypass) clamp HP to 1 and NEVER fire PhaseCompleted a second time
            Assert.IsFalse(boss.Health.TakeDamage(new DamageInfo(500, 1, 0f, 0f, true, _root)));
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(
                999, 1, 0f, 0f, false, _root, bypassDamageFilter: true, bypassInvulnerability: true)));
            Assert.AreEqual(1, boss.Health.Current);
            Assert.AreEqual(0, diedCount);
            Assert.AreEqual(1, completedCount);

            boss.AbortAndCleanup();
            Assert.IsInstanceOf<P2DormantState>(boss.ActiveState);
            Assert.AreEqual(0, boss.Context.Pools.TotalActiveCount);
        }

        [Test]
        public void SteadyStateTickAndFixedTick_AllocatesZeroManagedBytes()
        {
            DeathPhase2Controller boss = CreateController(out _, out _);
            boss.BeginCombat();

            // Warmup FSM, Motor, Animator, Director, and Pools
            for (int i = 0; i < 10; i++)
            {
                _fakeNow += 0.016f;
                boss.Tick(0.016f);
                boss.FixedTick(0.02f);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
            {
                _fakeNow += 0.016f;
                boss.Tick(0.016f);
                boss.FixedTick(0.02f);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.AreEqual(0L, allocated, $"Expected 0 B steady-state Tick/FixedTick allocation, got {allocated} B.");
        }

        [TestCase(DeathPhase2Action.GuillotineDive)]
        [TestCase(DeathPhase2Action.BlinkReap)]
        public void GrayPose_ChargingMustReadTellEvenWhenTheOldClipHasAdvanced(DeathPhase2Action action)
        {
            var boss = CreateController(out _, out _);
            boss.BeginCombat();
            Assert.IsTrue(boss.TryDispatchActionState(action));
            StepBossForSeconds(boss, 0.35f, 0.05f);
            Assert.IsTrue(boss.Context.IsChargingSkill);
            Assert.AreEqual(P2PreviewKey.Tell, boss.Context.PreviewPose.Key,
                "Charging needs an FSM-bound Tell, not a clip clock.");
        }

        private void TickPose(DeathPhase2Controller boss, float dt)
        {
            _fakeNow += dt;
            boss.Tick(dt);
            boss.FixedTick(dt);
        }

        [TestCase(false, 1, 0.008333333f)]
        [TestCase(false, -1, 0.05f)]
        [TestCase(true, 1, 0.05f)]
        [TestCase(true, -1, 0.008333333f)]
        public void GrayDive_TracksUntilPlungeAndLandsOnTheBoxTick(bool overdrive, int sign, float dt)
        {
            var boss = CreateController(out var data, out var player);
            boss.BeginCombat();
            var ctx = boss.Context;
            ctx.CurrentStage = overdrive ? DeathPhase2Stage.Stage2B : DeathPhase2Stage.Stage2A;
            ctx.Motor.SetFacing(sign);
            player.Controller.TeleportTo(new Vector2(-sign * 2, 0), sign);
            int boxes = 0;
            Vector2 box = default;
            ctx.PreviewBoxAttempt += (center, _, __) => { boxes++; box = center; };
            Assert.IsTrue(boss.TryDispatchActionState(DeathPhase2Action.GuillotineDive));
            Assert.AreEqual(-sign * 2, ctx.PreviewPose.Target.x);
            float t = 0f;
            float lockedX = sign * 11.55f; // test bounds +/-12.75 minus the 1.2 margin
            while (ctx.IsChargingSkill && t < 1f)
            {
                player.Controller.TeleportTo(new Vector2(sign * 12.5f, 0), sign);
                TickPose(boss, dt);
                t += dt;
                Assert.AreEqual(lockedX, ctx.PreviewPose.Target.x, 0.0001f);
                Assert.AreEqual(sign, ctx.PreviewPose.Facing);
                Assert.AreEqual(0, boxes);
                Assert.AreEqual(0, ctx.Pools.ActiveEclipseBladeCount);
                Assert.AreEqual(ctx.IsChargingSkill ? P2PreviewKey.Tell : P2PreviewKey.Commit, ctx.PreviewPose.Key);
            }
            Assert.That(t, Is.InRange(0.6199f, 0.6201f + dt));
            Assert.AreEqual(lockedX, ctx.Motor.MoveTarget.x, 0.0001f);
            player.Controller.TeleportTo(Vector2.zero, -sign);
            float flight = 0f;
            while (boxes == 0 && flight < 0.4f)
            {
                Assert.AreEqual(P2PreviewKey.Commit, ctx.PreviewPose.Key);
                Assert.AreEqual(lockedX, ctx.PreviewPose.Target.x, 0.0001f);
                bool arrived = ctx.Motor.HasArrived || ctx.CenterPosition.y <= ctx.FloorY + data.HitboxHalfHeightUnits + 0.1f;
                TickPose(boss, dt);
                flight += dt;
                if (!arrived && flight < 0.2299f) Assert.AreEqual(0, boxes);
                if (arrived || flight > 0.2301f) Assert.AreEqual(1, boxes);
            }
            Assert.AreEqual(1, boxes);
            Assert.AreEqual(P2PreviewKey.Active, ctx.PreviewPose.Key);
            Assert.AreEqual(lockedX, box.x, 0.0001f);
            Assert.AreEqual(lockedX, ctx.CenterPosition.x, 0.0001f);
            Assert.AreEqual(ctx.FloorY, ctx.FootY, 0.0001f);
            Assert.AreEqual(2, ctx.Pools.ActiveEclipseBladeCount);
            Assert.AreEqual(overdrive ? 2 : 0, ctx.Pools.ActiveLightningPillarCount);
            TickPose(boss, 0f);
            Assert.AreEqual(P2PreviewKey.Active, ctx.PreviewPose.Key);
            float recover = 0f;
            while (boss.ActiveState == boss.GuillotineDiveState && recover < 1f)
            {
                if (recover > 0.051f) Assert.AreEqual(P2PreviewKey.Recover, ctx.PreviewPose.Key);
                TickPose(boss, dt);
                recover += dt;
            }
            float expected = overdrive ? 0.48f : 0.62f;
            Assert.That(recover, Is.InRange(expected - 0.0001f, expected + dt + 0.0001f));
            Assert.AreEqual(1, boxes);
            Assert.AreEqual(P2PreviewKey.None, ctx.PreviewPose.Key);
        }

        [TestCase(false, 1, 0.013f)]
        [TestCase(false, -1, 0.06f)]
        [TestCase(true, 1, 0.06f)]
        [TestCase(true, -1, 0.013f)]
        public void GrayBlink_TracksEachCachedFlankAndRestartsOnlyAfterBreath(bool overdrive, int sign, float dt)
        {
            var boss = CreateController(out _, out var player);
            boss.BeginCombat();
            var ctx = boss.Context;
            ctx.CurrentStage = overdrive ? DeathPhase2Stage.Stage2B : DeathPhase2Stage.Stage2A;
            player.Controller.TeleportTo(new Vector2(-sign * 11f, 0f), sign);
            int boxes = 0;
            Vector2 box = default;
            ctx.PreviewBoxAttempt += (center, _, __) => { boxes++; box = center; };
            Assert.IsTrue(boss.TryDispatchActionState(DeathPhase2Action.BlinkReap));
            // The hero moves AND turns after caching the first flank. The second attack
            // must recompute its own flank rather than mirroring the original direction.
            player.Controller.TeleportTo(new Vector2(-sign * 8f, 0f), -sign);
            int count = overdrive ? 2 : 1;
            for (int beat = 1; beat <= count; beat++)
            {
                float tell = beat == 1 ? 0.52f : 0.34f;
                float x = -sign * (beat == 1 ? 11.55f : 10.2f);
                float t = 0f;
                bool committed = false;
                Assert.AreEqual(P2PreviewKey.Tell, ctx.PreviewPose.Key);
                TickPose(boss, 0f);
                while (boxes < beat && t < 0.8f)
                {
                    P2PreviewPose pose = ctx.PreviewPose;
                    Assert.AreEqual(beat, pose.Beat);
                    Assert.AreEqual(beat == 2 || t >= 0.30f, pose.Chimed);
                    Assert.AreEqual(x, pose.Target.x, 0.0001f);
                    Assert.AreEqual(1.8f, pose.Target.y, 0.0001f);
                    Assert.AreEqual(sign, pose.Facing);
                    if (t < tell - 0.1001f) Assert.AreEqual(P2PreviewKey.Tell, pose.Key);
                    if (t > tell - 0.0999f) Assert.AreEqual(P2PreviewKey.Commit, pose.Key);
                    committed |= pose.Key == P2PreviewKey.Commit;
                    TickPose(boss, dt);
                    t += dt;
                }
                Assert.IsTrue(committed);
                Assert.That(t, Is.InRange(tell - 0.0001f, tell + dt + 0.0001f));
                Assert.AreEqual(beat, boxes);
                Assert.AreEqual(P2PreviewKey.Active, ctx.PreviewPose.Key);
                Assert.AreEqual(sign, ctx.Motor.FacingDirection);
                Assert.AreEqual(x, ctx.CenterPosition.x, 0.0001f);
                Assert.AreEqual(x + sign * 1.1f, box.x, 0.0001f);
                Assert.AreEqual(2, ctx.Pools.ActiveAfterimageCount);
                t = 0f;
                while (ctx.PreviewPose.Key == P2PreviewKey.Active && t < 0.3f)
                {
                    TickPose(boss, dt);
                    t += dt;
                }
                Assert.That(t, Is.InRange(0.0799f, 0.0801f + dt));
                Assert.AreEqual(P2PreviewKey.Recover, ctx.PreviewPose.Key);
                t = 0f;
                while (ctx.PreviewPose.Key == P2PreviewKey.Recover && t < 1f)
                {
                    TickPose(boss, dt);
                    t += dt;
                }
                float wait = !overdrive ? 0.55f : beat == 1 ? 0.38f : 0.68f;
                Assert.That(t, Is.InRange(wait - 0.0001f, wait + dt + 0.0001f));
                Assert.AreEqual(beat, boxes);
            }
            Assert.AreEqual(P2PreviewKey.None, ctx.PreviewPose.Key);
        }

        [TestCase(DeathPhase2Action.GuillotineDive)]
        [TestCase(DeathPhase2Action.BlinkReap)]
        public void GrayPose_WithNoActiveAttackCannotLeakIntoAnotherState(DeathPhase2Action action)
        {
            var boss = CreateController(out _, out _);
            boss.BeginCombat();
            var ctx = boss.Context;
            Assert.IsTrue(boss.TryDispatchActionState(action));
            boss.enabled = false;
            Assert.AreEqual(P2PreviewKey.None, ctx.PreviewPose.Key);
            boss.enabled = true;
            Assert.Greater(boss.TryApplyStun(1f, isAirStomp: true), 0f);
            Assert.AreEqual(P2PreviewKey.None, ctx.PreviewPose.Key);
            Assert.IsTrue(boss.TryDispatchActionState(action));
            Assert.IsTrue(boss.TryDispatchActionState(DeathPhase2Action.SpireLattice));
            Assert.AreEqual(P2PreviewKey.None, ctx.PreviewPose.Key);
            Assert.IsTrue(boss.TryDispatchActionState(action));
            boss.AbortAndCleanup();
            Assert.AreEqual(P2PreviewKey.None, ctx.PreviewPose.Key);
            boss.BeginCombat();
            Assert.IsTrue(boss.TryDispatchActionState(action));
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(5000, 1, 0f, 0f, true, _root)));
            Assert.IsTrue(boss.IsPhaseCompleted);
            Assert.AreEqual(P2PreviewKey.None, ctx.PreviewPose.Key);
        }

        [Test]
        public void GrayPose_BoxOracleRejectsAnEarlyActiveSample()
        {
            var boss = CreateController(out _, out _);
            int boxes = 0;
            boss.BeginCombat();
            boss.Context.PreviewBoxAttempt += (_, __, ___) => boxes++;
            Assert.IsTrue(boss.TryDispatchActionState(DeathPhase2Action.BlinkReap));
            TickPose(boss, 0.455f);
            var commit = boss.Context.PreviewPose.Key;
            int beforeRelease = boxes;
            TickPose(boss, 0.07f);
            var active = boss.Context.PreviewPose.Key;
            void Check(P2PreviewKey key, int attempts) => Assert.AreEqual(attempts == 1, key == P2PreviewKey.Active);
            Check(commit, beforeRelease);
            Check(active, boxes);
            Assert.Throws<AssertionException>(() => Check(active, beforeRelease));
        }

        private const float CrossStep = 1f / 60f;

        private DeathPhase2Controller StartCross(int side, int distance, out BossDeathPlayerTestHarness player,
            bool overdrive = true, bool pair = false)
        {
            var boss = CreateController(out _, out player);
            boss.BeginCombat();
            var ctx = boss.Context;
            ctx.ApplyStageVisuals(overdrive ? DeathPhase2Stage.Stage2B : DeathPhase2Stage.Stage2A);
            float wall = side > 0 ? ctx.ArenaRightX : ctx.ArenaLeftX;
            player.Health.DamageFilter = _ => false;
            player.Controller.TeleportTo(new Vector2(wall - side * 1.5f, ctx.FloorY), side);
            ctx.Motor.SnapTo(new Vector2(wall - side * distance, ctx.FloorY + 3.9f));
            Physics2D.SyncTransforms();

            if (pair)
            {
                // Seed 42 takes the pair branch. Remove competing pairs, not the real AI/breath/dispatch.
                ctx.PutSkillOnCooldown(DeathPhase2SkillId.P2_02_SpireLattice, boss.Now);
                ctx.PutSkillOnCooldown(DeathPhase2SkillId.P2_01_GuillotineDive, boss.Now);
                boss.Tick(0f);
                Assert.AreEqual(RhythmPairId.CrossToBlink, ctx.Director.ActiveRhythmPair);
                Assert.IsTrue(ctx.ActiveDecision.IsRhythmPairFirst);
            }
            else Assert.IsTrue(boss.TryDispatchActionState(DeathPhase2Action.CrossRend));
            Assert.AreSame(boss.CrossRendState, boss.ActiveState);
            return boss;
        }

        [TestCase(false, 1, 3)]
        [TestCase(false, -1, 9)]
        [TestCase(true, 1, 3)]
        [TestCase(true, -1, 3)]
        [TestCase(true, 1, 9)]
        [TestCase(true, -1, 9)]
        [TestCase(true, 1, 21)]
        [TestCase(true, -1, 21)]
        public void CrossRend_OnlyLevelReturnsInward_WithoutDelayingRecoveryOrPairB(bool overdrive, int side, int distance)
        {
            var boss = StartCross(side, distance, out _, overdrive, pair: overdrive);
            var ctx = boss.Context;
            float wall = side > 0 ? ctx.ArenaRightX : ctx.ArenaLeftX;
            var blades = ctx.Pools.ActiveEclipseBlades;
            int exit = !overdrive ? 97 : distance == 3 ? 106 : 89;
            int contact = -1, birth = -1, stamp = -1, blink = -1;
            EclipseBladeProjectile level = null, ribbon = null;
            float travel = 0f;

            for (int step = 1; step <= (overdrive ? 160 : 112); step++)
            {
                StepBossForSeconds(boss, CrossStep, CrossStep);
                if (step < 41) Assert.AreEqual(0, blades.Count);
                if (step == 41)
                {
                    Assert.AreEqual(2, blades.Count);
                    foreach (var blade in blades)
                    {
                        Assert.AreEqual(distance, side * (wall - blade.Position.x), .001f);
                        if (Mathf.Abs(blade.Velocity.y) > .001f) continue;
                        Assert.IsNull(level);
                        level = blade;
                        Assert.AreEqual(15.5f, side * level.Velocity.x, .001f);
                    }
                    Assert.IsNotNull(level);
                }

                if (contact < 0 && level != null && !level.IsActiveInPool)
                {
                    contact = step;
                    Assert.AreEqual(wall, level.Position.x, .001f);
                }
                foreach (var blade in blades)
                {
                    if (side * blade.Velocity.x >= 0f) continue;
                    Assert.IsTrue(overdrive);
                    if (birth < 0)
                    {
                        Assert.Greater(contact, 0);
                        birth = step;
                        ribbon = blade;
                        stamp = ribbon.TrailClearCount;
                        Assert.AreEqual(.45f, (birth - contact) * CrossStep, CrossStep + .0001f);
                        Assert.AreEqual(.6f, side * (wall - ribbon.Position.x), .001f);
                        Assert.AreEqual(ctx.FloorY + 2.4f, ribbon.Position.y, .001f);
                        Assert.AreEqual(.65f, ribbon.HitboxSize.y, .001f);
                        Assert.AreEqual(0f, ribbon.Velocity.y, .001f);
                    }
                    Assert.AreSame(ribbon, blade, "Duplicate return");
                    Assert.AreEqual(stamp, blade.TrailClearCount, "Reactivated return");
                    travel = side * (wall - blade.Position.x) - .6f;
                    Assert.AreEqual((step - birth) * CrossStep * 15.5f * 1.15f, travel, .001f);
                }

                if (step < exit) Assert.AreSame(boss.CrossRendState, boss.ActiveState);
                if (step == exit)
                {
                    Assert.AreSame(boss.ActionSelectState, boss.ActiveState);
                    Assert.AreEqual(1, ctx.StormCharge);
                    var ready = ctx.BuildPerceptionSnapshot(boss.Now).SkillReadyAt;
                    Assert.AreEqual(boss.Now + 5.8f, ready[(int)DeathPhase2SkillId.P2_04_CrossRend], .001f);
                    if (overdrive) Assert.AreEqual(.38f, ctx.AiLockUntil - boss.Now, .001f);
                }
                if (overdrive && blink < 0 && boss.ActiveState == boss.BlinkReapState)
                {
                    blink = step;
                    Assert.IsTrue(ctx.ActiveDecision.IsRhythmPairFollowUp);
                    Assert.AreEqual(RhythmPairId.CrossToBlink, ctx.ActiveDecision.RhythmPair);
                    Assert.That((blink - exit) * CrossStep, Is.InRange(.38f, .38f + CrossStep));
                }
            }
            Assert.Greater(contact, 0);
            if (!overdrive) { Assert.AreEqual(-1, birth); return; }
            Assert.Greater(blink, 0);
            Assert.GreaterOrEqual(travel, 2f);
            if (distance == 21) Assert.Greater(contact, blink, "Late wall after follow-up entered");
        }

        [TestCase("stun", 46)]
        [TestCase("stun", 80)]
        [TestCase("stun", 94)]
        [TestCase("recall", 94)]
        [TestCase("recast", 94)]
        [TestCase("abort", 94)]
        [TestCase("reset", 94)]
        [TestCase("death", 94)]
        [TestCase("stage", 94)]
        [TestCase("replace", 80)]
        [TestCase("recycle", 46)]
        public void CrossRend_CancelledOrRecycledCastCannotReturn(string cause, int at)
        {
            var boss = StartCross(1, 9, out _);
            var ctx = boss.Context;
            EclipseBladeProjectile level = null;
            for (int step = 1; step <= 115; step++)
            {
                StepBossForSeconds(boss, CrossStep, CrossStep);
                if (step == 41)
                {
                    foreach (var blade in ctx.Pools.ActiveEclipseBlades)
                        if (Mathf.Abs(blade.Velocity.y) < .001f) level = blade;
                    Assert.IsNotNull(level);
                }
                if (step == at)
                {
                    Assert.AreEqual(at < 76, level.IsActiveInPool);
                    if (at >= 76) Assert.AreEqual(ctx.ArenaRightX, level.Position.x, .001f);
                    if (at >= 89) Assert.AreSame(boss.ActionSelectState, boss.ActiveState);
                    switch (cause)
                    {
                        case "stun": Assert.Greater(boss.TryApplyStun(1f), 0f); break;
                        case "recall": ctx.Pools.ReturnAllToPool(); break;
                        case "recast": Assert.IsTrue(boss.TryDispatchActionState(DeathPhase2Action.CrossRend)); break;
                        case "abort": boss.AbortAndCleanup(); boss.BeginCombat(); break;
                        case "reset": boss.PrepareForIntro(); boss.BeginCombat(); ctx.ApplyStageVisuals(DeathPhase2Stage.Stage2B); break;
                        case "death":
                            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(5000, 1, 0f, 0f, true, _root)));
                            Assert.IsTrue(boss.IsPhaseCompleted);
                            break;
                        case "stage": ctx.ApplyStageVisuals(DeathPhase2Stage.Stage2A); break;
                        case "replace": Assert.IsTrue(boss.TryDispatchActionState(DeathPhase2Action.SpireLattice)); break;
                        case "recycle":
                            // Adversarial negative only: replay a stale handler on the next real wall of the same object.
                            var stale = BossDeathPlayerTestHarness.GetPrivateField<Action<EclipseBladeProjectile, Vector2>>(
                                level, "_onWallHit");
                            Assert.IsNotNull(stale);
                            level.ReturnToPool();
                            var reused = ctx.Pools.RentEclipseBlade();
                            Assert.AreSame(level, reused);
                            reused.Activate(new Vector2(ctx.ArenaRightX - .05f, .8f), Vector2.right * 15.5f,
                                new Vector2(1.8f, .9f), 2f, 22, ctx.PlayerTargetMask, clampToArenaXBounds: true,
                                arenaLeftX: ctx.ArenaLeftX, arenaRightX: ctx.ArenaRightX, onWallHit: stale);
                            break;
                        default: Assert.Fail(cause); break;
                    }
                    ctx.LockAi(4f, boss.Now); // Isolate cancellation from a new random cast.
                }
                foreach (var blade in ctx.Pools.ActiveEclipseBlades)
                    Assert.GreaterOrEqual(blade.Velocity.x, 0f, "Cancelled cast emitted a return");
            }
        }

        [TestCase(0f, false, 0)]
        [TestCase(1.6f, false, 18)]
        [TestCase(1.6f, true, 0)]
        public void CrossRend_ReturnDamageHonorsLaneAndDodgeFilter(float feet, bool dodge, int damage)
        {
            var boss = StartCross(1, 3, out var hero);
            var ctx = boss.Context;
            for (int i = 0; i < 79; i++) StepBossForSeconds(boss, CrossStep, CrossStep);
            Assert.AreEqual(1, ctx.Pools.ActiveEclipseBladeCount);
            Assert.Less(ctx.Pools.ActiveEclipseBlades[0].Velocity.x, 0f);
            hero.Controller.TeleportTo(new Vector2(ctx.ArenaRightX - 1.5f, ctx.FloorY + feet), 1);
            Physics2D.SyncTransforms();
            hero.Health.DamageFilter = _ => !dodge;
            int before = hero.Health.Current;
            for (int i = 0; i < 10; i++) StepBossForSeconds(boss, CrossStep, CrossStep);
            Assert.AreEqual(damage, before - hero.Health.Current);
        }

        private static LineRenderer[] CrossCue(DeathPhase2Controller boss)
        {
            Transform searchRoot = boss.Context?.Pools?.PoolRoot != null ? boss.Context.Pools.PoolRoot : boss.transform;
            var allCue = Array.FindAll(searchRoot.GetComponentsInChildren<LineRenderer>(true),
                line => line.name.StartsWith("P2_ReturnCue_", StringComparison.Ordinal));
            var cue = Array.FindAll(allCue,
                line => !line.name.EndsWith("Backing", StringComparison.Ordinal));
            var backing = Array.FindAll(allCue,
                line => line.name.EndsWith("Backing", StringComparison.Ordinal));
            Assert.AreEqual(2, cue.Length, "A single prewarmed plasma cue pair per pool");
            Assert.AreEqual(2, backing.Length, "A single prewarmed #07040C backing pair per pool");
            return cue;
        }

        private static void AssertCrossBars(LineRenderer[] wires, Vector2 origin, int side)
        {
            Assert.AreEqual(2, wires.Length);
            float signedGap = 0f;
            foreach (var wire in wires)
            {
                Assert.IsTrue(wire.enabled && wire.gameObject.activeInHierarchy && !wire.forceRenderingOff);
                Assert.IsTrue(wire.useWorldSpace);
                Assert.GreaterOrEqual(wire.positionCount, 8, "Not a straight laser");
                Vector3 tail = wire.GetPosition(0);
                Vector3 tip = wire.GetPosition(wire.positionCount - 1);
                Assert.That(side * (tail.x - origin.x), Is.InRange(1f, 1.10f + .001f));
                Assert.That(side * (origin.x - tip.x), Is.InRange(1f, 1.10f + .001f));
                if (signedGap != 0f) Assert.Less(signedGap * (tail.y - origin.y), 0f);
                signedGap = tail.y - origin.y;
                int teeth = 0;
                for (int i = 0; i < wire.positionCount; i++)
                {
                    var p = wire.GetPosition(i);
                    Assert.LessOrEqual(Mathf.Abs(p.x - origin.x), 1.101f);
                    Assert.LessOrEqual(Mathf.Abs(p.y - origin.y) + wire.widthMultiplier * .5f, .325f);
                    if (i > 0 && i + 1 < wire.positionCount &&
                        (wire.GetPosition(i - 1).y - p.y) * signedGap > 0f &&
                        (wire.GetPosition(i + 1).y - p.y) * signedGap > 0f) teeth++;
                }
                Assert.GreaterOrEqual(teeth, 2);
            }
        }

        [TestCase(true, 1, 3, 79)]
        [TestCase(true, -1, 3, 79)]
        [TestCase(true, 1, 9, 102)]
        [TestCase(true, -1, 9, 102)]
        [TestCase(true, 1, 21, 149)]
        [TestCase(false, 1, 3, 79)]
        public void CrossRend_WireTracksOverlapAndClearsOnPoolReuse(bool overdrive, int side, int distance, int snap)
        {
            var boss = StartCross(side, distance, out _, overdrive, pair: overdrive);
            var ctx = boss.Context;
            var cue = CrossCue(boss);
            float wall = side > 0 ? ctx.ArenaRightX : ctx.ArenaLeftX;
            var origin = new Vector2(wall - side * .6f, ctx.FloorY + 2.4f);
            int warnings = 0, live = 0;
            float firstY = 0f;
            EclipseBladeProjectile ribbon = null;
            for (int step = 1; step <= snap + 4; step++)
            {
                StepBossForSeconds(boss, CrossStep, CrossStep);
                bool warning = overdrive && step >= snap - 9 && step < snap;
                foreach (var line in cue) Assert.AreEqual(warning, line.enabled, "cue tick " + step);
                if (warning)
                {
                    warnings++;
                    AssertCrossBars(cue, origin, side);
                    float y = cue[0].GetPosition(0).y;
                    if (step == snap - 9) firstY = y;
                    if (step == snap - 5) Assert.Greater(Mathf.Abs(y - firstY), .06f);
                }

                foreach (var b in ctx.Pools.ActiveEclipseBlades)
                {
                    var lines = b.GetComponentsInChildren<LineRenderer>(true);
                    bool inbound = side * b.Velocity.x < 0f;
                    Assert.AreEqual(inbound, b.GetComponent<SpriteRenderer>().forceRenderingOff);
                    Assert.AreEqual(inbound, b.TrailRenderer.forceRenderingOff);
                    if (!inbound)
                    {
                        foreach (var line in lines) Assert.IsFalse(line.enabled, "Outgoing blade has return art");
                        continue;
                    }
                    Assert.IsTrue(overdrive && step >= snap);
                    live++;
                    ribbon = b;
                    var plasmaLines = Array.FindAll(lines,
                        line => !line.name.EndsWith("Backing", StringComparison.Ordinal));
                    var backingLines = Array.FindAll(lines,
                        line => line.name.EndsWith("Backing", StringComparison.Ordinal));
                    Assert.AreEqual(2, backingLines.Length, "Inbound return wire must render 2 #07040C backing wires.");
                    foreach (var backing in backingLines) Assert.IsTrue(backing.enabled, "Inbound backing wire must be enabled.");
                    AssertCrossBars(plasmaLines, b.Position, side);
                }
            }
            Assert.AreEqual(overdrive ? 9 : 0, warnings);
            Assert.AreEqual(overdrive ? 5 : 0, live);
            if (!overdrive) return;
            var sprite = ribbon.GetComponent<SpriteRenderer>();
            var material = sprite.sharedMaterial;
            var original = sprite.sprite;
            var pair = ribbon.GetComponentsInChildren<LineRenderer>(true);
            ribbon.ReturnToPool();
            var next = ctx.Pools.RentEclipseBlade();
            Assert.AreSame(ribbon, next);
            next.Activate(origin, Vector2.right, new Vector2(1.8f, .9f), 1f, 22, ctx.PlayerTargetMask);
            Assert.IsTrue(sprite.enabled && !sprite.forceRenderingOff && !next.TrailRenderer.forceRenderingOff);
            Assert.AreSame(original, sprite.sprite);
            Assert.AreSame(material, sprite.sharedMaterial);
            foreach (var wire in pair) Assert.IsFalse(wire.enabled);
        }

        [TestCase("recall")]
        [TestCase("stun")]
        [TestCase("recast")]
        [TestCase("abort")]
        [TestCase("death")]
        [TestCase("stage")]
        public void CrossRend_WarningStopsAfterInterruptedPostRecovery(string reason)
        {
            var boss = StartCross(1, 9, out _);
            var ctx = boss.Context;
            var cue = CrossCue(boss);
            for (int i = 0; i < 94; i++) StepBossForSeconds(boss, CrossStep, CrossStep);
            Assert.AreSame(boss.ActionSelectState, boss.ActiveState);
            foreach (var line in cue) Assert.IsTrue(line.enabled);
            switch (reason)
            {
                case "recall": ctx.Pools.ReturnAllToPool(); break;
                case "stun": Assert.Greater(boss.TryApplyStun(1f), 0f); break;
                case "recast": Assert.IsTrue(boss.TryDispatchActionState(DeathPhase2Action.CrossRend)); break;
                case "abort": boss.AbortAndCleanup(); break;
                case "death": Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(5000, 1, 0f, 0f, true, _root))); break;
                case "stage": ctx.ApplyStageVisuals(DeathPhase2Stage.Stage2A); break;
                default: Assert.Fail(reason); break;
            }
            for (int i = 0; i < 12; i++)
            {
                StepBossForSeconds(boss, CrossStep, CrossStep);
                foreach (var line in cue) Assert.IsFalse(line.enabled);
                Assert.AreEqual(0, ctx.Pools.ActiveEclipseBladeCount);
            }
        }

        [Test]
        public void SpireLattice_Stage2B_AppliesWaveABStyles_AndResetsCleanlyOnExpiryAndInterrupt()
        {
            DeathPhase2Controller boss = CreateController(out _, out BossDeathPlayerTestHarness player);
            boss.BeginCombat();
            boss.Context.ApplyStageVisuals(DeathPhase2Stage.Stage2B);

            Assert.IsTrue(boss.TryDispatchActionState(DeathPhase2Action.SpireLattice));
            Assert.AreEqual(3, boss.Context.Pools.ActiveLightningPillarCount,
                "Stage 2B Spire must spawn 3 Wave A pillars immediately and stagger Wave B by +0.25s.");
            StepBossForSeconds(boss, 0.30f, stepDt: 0.05f);
            Assert.AreEqual(6, boss.Context.Pools.ActiveLightningPillarCount,
                "Stage 2B Spire must spawn 3 Wave A + 3 staggered Wave B pillars after 0.25s.");

            int waveACount = 0;
            int waveBCount = 0;
            for (int i = 0; i < boss.Context.Pools.ActiveLightningPillars.Count; i++)
            {
                if (boss.Context.Pools.ActiveLightningPillars[i].IsSecondaryWaveStyle) waveBCount++;
                else waveACount++;
            }

            Assert.AreEqual(3, waveACount, "Expected 3 Wave A pillars in Stage 2B Spire.");
            Assert.AreEqual(3, waveBCount, "Expected 3 Wave B pillars in Stage 2B Spire.");

            // Let Stage 2B Spire expire naturally
            StepBossUntilState<P2ActionSelectState>(boss, maxSeconds: 4.0f, stepDt: 0.05f);
            Assert.IsInstanceOf<P2ActionSelectState>(boss.ActiveState);
            Assert.AreEqual(0, boss.Context.Pools.ActiveLightningPillarCount);

            // Interrupt Stage 2B Spire BEFORE 0.25s Wave B spawn -> cancels pending Wave B cleanly
            Assert.IsTrue(boss.TryDispatchActionState(DeathPhase2Action.SpireLattice));
            Assert.AreEqual(3, boss.Context.Pools.ActiveLightningPillarCount);
            Assert.Greater(boss.TryApplyStun(0.5f, isAirStomp: true), 0f);
            Assert.AreEqual(0, boss.Context.Pools.ActiveLightningPillarCount);
            StepBossForSeconds(boss, 0.35f, stepDt: 0.05f);
            Assert.AreEqual(0, boss.Context.Pools.ActiveLightningPillarCount,
                "Interrupted Stage 2B Spire must NOT spawn delayed Wave B pillars.");

            StepBossUntilState<P2ActionSelectState>(boss, maxSeconds: 2.0f, stepDt: 0.05f);
            boss.Context.ApplyStageVisuals(DeathPhase2Stage.Stage2A);
            Assert.IsTrue(boss.TryDispatchActionState(DeathPhase2Action.SpireLattice));
            Assert.AreEqual(4, boss.Context.Pools.ActiveLightningPillarCount);
            for (int i = 0; i < boss.Context.Pools.ActiveLightningPillars.Count; i++)
            {
                Assert.IsFalse(boss.Context.Pools.ActiveLightningPillars[i].IsSecondaryWaveStyle,
                    "Stage 2A Spire pillars must never inherit stale Wave B style after an interrupted Stage 2B cast.");
            }
        }

        [Test]
        public void EclipseJudgement_Beat2FloorBeam_AndBeat3CollapseBurst_ActivateAndCleanUpOnOverheatAndInterrupt()
        {
            DeathPhase2Controller boss = CreateController(out _, out BossDeathPlayerTestHarness player);
            player.Health.DamageFilter = _ => false;
            boss.BeginCombat();
            boss.Context.ApplyStageVisuals(DeathPhase2Stage.Stage2B);

            bool IsFloorSweepActive()
            {
                var floorProp = typeof(BossSubEntityPools).GetProperty(
                    "FloorSweepVfx",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Assert.IsNotNull(floorProp, "BossSubEntityPools must expose internal FloorSweepVfx helper.");
                object helper = floorProp.GetValue(boss.Context.Pools);
                Assert.IsNotNull(helper, "FloorSweepVfx must be prewarmed.");
                var activeProp = helper.GetType().GetProperty(
                    "IsActive",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                Assert.IsNotNull(activeProp);
                return (bool)activeProp.GetValue(helper);
            }

            // 1. Normal Beat 1 -> Beat 2 (Floor Sweep Beam) -> Beat 3 (Collapse Windup + Burst) -> Overheat cleanup
            boss.Context.SetStormCharge(5);
            Assert.IsTrue(boss.TryDispatchActionState(DeathPhase2Action.EclipseJudgement));
            Assert.IsFalse(IsFloorSweepActive(), "Floor sweep beam must not activate during Beat 1.");

            StepBossForSeconds(boss, 2.35f, stepDt: 0.05f); // Beat 2 telegraph
            Assert.IsTrue(IsFloorSweepActive(), "Beat 2 must activate FloorSweepVfx telegraph across FloorY.");

            StepBossForSeconds(boss, 0.75f, stepDt: 0.05f); // Beat 2 firing (~3.10s)
            Assert.IsTrue(IsFloorSweepActive(), "Beat 2 FloorSweepVfx must remain active while firing horizontal plasma sweep.");

            StepBossForSeconds(boss, 1.50f, stepDt: 0.05f); // Beat 3 windup (~4.60s)
            Assert.AreEqual(1, boss.Context.Pools.ActiveSafeRingCount, "Beat 3 windup must show EclipseSafeRingOverlay.");
            Assert.IsFalse(boss.Context.Pools.ActiveSafeRings[0].IsBursting);

            StepBossForSeconds(boss, 0.90f, stepDt: 0.05f); // Beat 3 collapse burst (~5.50s, past 0.85s windup)
            Assert.AreEqual(1, boss.Context.Pools.ActiveSafeRingCount, "Beat 3 detonation must keep ring active in collapse burst state.");
            Assert.IsTrue(boss.Context.Pools.ActiveSafeRings[0].IsBursting, "DetonateBeat3Collapse must trigger EclipseSafeRingOverlay.TriggerCollapseBurst.");

            StepBossForSeconds(boss, 1.10f, stepDt: 0.05f); // Overheat (~6.60s)
            Assert.IsTrue(boss.Context.IsOverheatVulnerable);
            Assert.IsFalse(IsFloorSweepActive(), "Beat 2 FloorSweepVfx must be cleaned up by Overheat.");
            Assert.AreEqual(0, boss.Context.Pools.ActiveSafeRingCount, "Beat 3 Collapse Burst must finish and return cleanly before Overheat.");

            // 2. AbortAndCleanup mid-Beat 2 & mid-Beat 3 burst must leave zero active beam/ring VFX
            boss.AbortAndCleanup();
            boss.PrepareForIntro();
            boss.BeginCombat();
            boss.Context.SetStormCharge(5);
            Assert.IsTrue(boss.TryDispatchActionState(DeathPhase2Action.EclipseJudgement));
            StepBossForSeconds(boss, 2.50f, stepDt: 0.05f);
            Assert.IsTrue(IsFloorSweepActive());
            boss.AbortAndCleanup();
            Assert.IsFalse(IsFloorSweepActive(), "AbortAndCleanup mid-Beat 2 must immediately hide FloorSweepVfx.");
            Assert.AreEqual(0, boss.Context.Pools.TotalActiveCount);

            boss.PrepareForIntro();
            boss.BeginCombat();
            boss.Context.SetStormCharge(5);
            Assert.IsTrue(boss.TryDispatchActionState(DeathPhase2Action.EclipseJudgement));
            StepBossForSeconds(boss, 5.50f, stepDt: 0.05f);
            Assert.AreEqual(1, boss.Context.Pools.ActiveSafeRingCount);
            Assert.IsTrue(boss.Context.Pools.ActiveSafeRings[0].IsBursting);
            boss.AbortAndCleanup();
            Assert.AreEqual(0, boss.Context.Pools.ActiveSafeRingCount, "AbortAndCleanup mid-Beat 3 burst must return ring immediately.");
            Assert.IsFalse(IsFloorSweepActive());
        }

        [Test]
        public void TryDealBoxDamage_RotatedLanceAndCrouchCollider_HonorsObbAngleAndPlayerColliderHeight()
        {
            DeathPhase2Controller boss = CreateController(out _, out BossDeathPlayerTestHarness player);
            boss.BeginCombat();

            // Vertical (90 deg) Voltaic Lance (width=3.2 along Y, height=1.35 along X) centered at (0, 2.0):
            // Player standing at (1.5, 0) has center (1.5, 0.8), half (0.4, 0.77) -> X span [1.1, 1.9], outside lance X span [-0.675, 0.675].
            // Unrotated AABB fallback previously produced a phantom hit here (1.5 <= 1.6 + 0.4).
            player.Controller.TeleportTo(new Vector2(1.5f, 0f), 1);
            Physics2D.SyncTransforms();
            int hpBefore = player.Health.Current;
            bool missedRotated = boss.Context.TryDealBoxDamage(
                center: new Vector2(0f, 2.0f),
                size: new Vector2(3.2f, 1.35f),
                angleDeg: 90f,
                damage: 32,
                isProjectile: false);
            Assert.IsFalse(missedRotated, "Player outside rotated vertical lance corridor must NOT take phantom AABB damage.");
            Assert.AreEqual(hpBefore, player.Health.Current);

            // Positive control: Player centered directly on the vertical lance shaft (0, 0) -> center (0, 0.8), top 1.57 overlaps lance Y [0.4, 3.6]
            player.Controller.TeleportTo(new Vector2(0f, 0f), 1);
            Physics2D.SyncTransforms();
            bool hitRotated = boss.Context.TryDealBoxDamage(
                center: new Vector2(0f, 2.0f),
                size: new Vector2(3.2f, 1.35f),
                angleDeg: 90f,
                damage: 32,
                isProjectile: false);
            Assert.IsTrue(hitRotated, "Player inside rotated vertical lance shaft must take damage.");
            Assert.AreEqual(hpBefore - 32, player.Health.Current);

            // Crouch negative control: shrink player BoxCollider2D to crouching height (top at 0.85u) under a box whose bottom is at 1.20u
            player.Health.RestoreFull();
            player.Collider.size = new Vector2(0.8f, 0.85f);
            player.Collider.offset = new Vector2(0f, 0.425f);
            Physics2D.SyncTransforms();
            bool hitWhileCrouching = boss.Context.TryDealBoxDamage(
                center: new Vector2(0f, 1.60f),
                size: new Vector2(2.4f, 0.80f),
                angleDeg: 0f,
                damage: 20,
                isProjectile: false);
            Assert.IsFalse(hitWhileCrouching, "Crouching player whose BoxCollider2D clears a high horizontal box must NOT be hit by standing fallback.");
            Assert.AreEqual(player.Health.Max, player.Health.Current);
        }

        [Test]
        public void P2EclipseJudgement_Beat2FloorBeam_DamagesAcross580msWindow_WithSingleHitDedup_AndRollLandingCase()
        {
            DeathPhase2Controller boss = CreateController(out _, out BossDeathPlayerTestHarness player);
            player.Health.Initialize(100, invulnerabilityAfterHit: 0f);
            player.Controller.TeleportTo(new Vector2(0f, 0f), 1);
            Physics2D.SyncTransforms();

            boss.BeginCombat();
            boss.Context.SetStormCharge(5);
            Assert.IsTrue(boss.TryDispatchActionState(DeathPhase2Action.EclipseJudgement));

            // 1. Dodge-roll i-frames active across Beat 1 (2.20s) + Beat 2 telegraph (0.80s) + beam onset (t=0ms -> 3.00s)
            player.Health.DamageFilter = _ => false;
            StepBossForSeconds(boss, 3.02f, stepDt: 0.02f);
            Assert.AreEqual(100, player.Health.Current, "Beat 2 floor beam t=0ms under i-frames must deal 0 damage.");

            // 2. Roll lands inside the 580ms floor beam at t=+300ms -> takes exact 24 damage ONCE
            StepBossForSeconds(boss, 0.28f, stepDt: 0.02f); // beamT ~= 0.30s
            player.Health.DamageFilter = null;
            StepBossForSeconds(boss, 0.02f, stepDt: 0.02f);
            Assert.AreEqual(76, player.Health.Current, "Roll landing at beam t=300ms must take exact 24 Beat 2 beam damage.");

            // 3. Remaining ticks at t=400ms and t=550ms with 0s post-hit i-frames -> 0 extra damage (single-hit dedup!)
            StepBossForSeconds(boss, 0.10f, stepDt: 0.02f); // beamT ~= 0.42s
            Assert.AreEqual(76, player.Health.Current, "Beam tick at t=400ms must NOT double-hit (dedup active).");
            StepBossForSeconds(boss, 0.12f, stepDt: 0.02f); // beamT ~= 0.54s
            Assert.AreEqual(76, player.Health.Current, "Beam tick at t=550ms must NOT double-hit (dedup active).");

            // 4. Negative control: i-frames held across full 580ms window -> dropping i-frames at t=620ms takes 0 damage
            boss.AbortAndCleanup();
            boss.PrepareForIntro();
            boss.BeginCombat();
            player.Health.Initialize(100, invulnerabilityAfterHit: 0f);
            player.Controller.TeleportTo(new Vector2(0f, 0f), 1);
            Physics2D.SyncTransforms();

            boss.Context.SetStormCharge(5);
            Assert.IsTrue(boss.TryDispatchActionState(DeathPhase2Action.EclipseJudgement));
            player.Health.DamageFilter = _ => false;
            StepBossForSeconds(boss, 3.66f, stepDt: 0.02f); // ~3.02s onset + 0.64s > 0.58s window
            player.Health.DamageFilter = null;
            StepBossForSeconds(boss, 0.08f, stepDt: 0.02f);
            Assert.AreEqual(100, player.Health.Current, "Expired Beat 2 floor beam (>580ms) must deal 0 damage.");
        }

        [Test]
        public void TryDealCircleDamage_UsesPlayerBoxColliderWithEdgeRadius_RespectsCrouch_AndAllocatesZeroBytes()
        {
            DeathPhase2Controller boss = CreateController(out _, out BossDeathPlayerTestHarness player);
            player.Health.Initialize(100, invulnerabilityAfterHit: 0f);
            boss.BeginCombat();

            player.Controller.TeleportTo(Vector2.zero, 1);
            player.Collider.size = new Vector2(0.80f, 1.54f);
            player.Collider.offset = new Vector2(0f, 0.77f);
            player.Collider.edgeRadius = 0f;
            Physics2D.SyncTransforms();

            // 1. Standing hit: circle at upper torso (0, 1.50) r=0.25 overlaps standing box Y [0..1.54]
            Assert.IsTrue(boss.Context.TryDealCircleDamage(new Vector2(0f, 1.50f), 0.25f, 20),
                "Standing player must be hit by upper torso circle.");
            Assert.AreEqual(80, player.Health.Current);

            // 2. Crouched miss: shrink BoxCollider2D to crouch height Y [0..0.85] -> circle bottom 1.25 clears cleanly
            player.Health.RestoreFull();
            player.Collider.size = new Vector2(0.80f, 0.85f);
            player.Collider.offset = new Vector2(0f, 0.425f);
            player.Collider.edgeRadius = 0f;
            Physics2D.SyncTransforms();

            Assert.IsFalse(boss.Context.TryDealCircleDamage(new Vector2(0f, 1.50f), 0.25f, 20),
                "Crouched player whose BoxCollider2D clears circle must NOT take damage.");
            Assert.AreEqual(100, player.Health.Current);

            // 3. Edge + edgeRadius hit: base box halfX=0.40, circle at x=0.70 r=0.20 misses when edgeRadius=0,
            //    but hits when edgeRadius=0.15 expands effective halfX to 0.55 (0.70 - 0.55 = 0.15 <= 0.20)
            Assert.IsFalse(boss.Context.TryDealCircleDamage(new Vector2(0.70f, 0.425f), 0.20f, 18),
                "Circle outside unexpanded box edge must miss when edgeRadius == 0.");
            player.Collider.edgeRadius = 0.15f;
            Physics2D.SyncTransforms();

            Assert.IsTrue(boss.Context.TryDealCircleDamage(new Vector2(0.70f, 0.425f), 0.20f, 18),
                "Circle overlapping edgeRadius-expanded BoxCollider2D must hit.");
            Assert.AreEqual(82, player.Health.Current);

            // 4. Zero steady-state managed allocation across 60 TryDealCircleDamage calls
            player.Health.DamageFilter = _ => false;
            for (int w = 0; w < 6; w++)
            {
                boss.Context.TryDealCircleDamage(new Vector2(0.70f, 0.425f), 0.20f, 18);
                boss.Context.TryDealCircleDamage(new Vector2(5.0f, 5.0f), 0.20f, 18);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
            {
                boss.Context.TryDealCircleDamage(new Vector2(0.70f, 0.425f), 0.20f, 18);
                boss.Context.TryDealCircleDamage(new Vector2(5.0f, 5.0f), 0.20f, 18);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            player.Health.DamageFilter = null;

            Assert.AreEqual(0L, allocated, $"Expected 0 B steady-state allocation in TryDealCircleDamage, saw {allocated} B.");
        }

        private DeathPhase2Controller CreateController(
            out BossDeathPhase2Data data,
            out BossDeathPlayerTestHarness player)
        {
            data = ScriptableObject.CreateInstance<BossDeathPhase2Data>();
            _created.Add(data);

            var boundsGo = new GameObject("Bounds");
            boundsGo.transform.SetParent(_root.transform);
            var bounds = boundsGo.AddComponent<DeathArenaBounds>();
            bounds.ConfigureFallbackBounds(-12.75f, 12.75f, 0f, 15f);

            player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(-4f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");

            var bossGo = new GameObject("BossDeathPhase2");
            bossGo.transform.SetParent(_root.transform);
            bossGo.layer = BossDeathPlayerTestHarness.EnemyLayer;
            bossGo.transform.position = new Vector3(3.5f, 4.2f, 0f);
            bossGo.AddComponent<Health>();
            bossGo.AddComponent<BoxCollider2D>();

            var visualGo = new GameObject("Visual");
            visualGo.transform.SetParent(bossGo.transform, false);
            visualGo.AddComponent<SpriteRenderer>();
            visualGo.AddComponent<Animator>();

            var controller = bossGo.AddComponent<DeathPhase2Controller>();
            controller.AutoStepInUnityLifecycle = false;
            controller.Clock = () => _fakeNow;
            controller.InitializeForTests(data, bounds, player.Controller, new SeededGameRandom(42u));
            Physics2D.SyncTransforms();
            return controller;
        }

        private void StepBossForSeconds(DeathPhase2Controller boss, float totalSeconds, float stepDt)
        {
            int steps = Mathf.CeilToInt(totalSeconds / stepDt);
            for (int i = 0; i < steps; i++)
            {
                _fakeNow += stepDt;
                boss.Tick(stepDt);
                boss.FixedTick(stepDt);
            }
        }

        private void StepBossUntilState<TState>(DeathPhase2Controller boss, float maxSeconds, float stepDt)
            where TState : class
        {
            int steps = Mathf.CeilToInt(maxSeconds / stepDt);
            for (int i = 0; i < steps; i++)
            {
                _fakeNow += stepDt;
                boss.Tick(stepDt);
                boss.FixedTick(stepDt);
                if (boss.ActiveState is TState)
                {
                    return;
                }
            }
        }
    }
}
