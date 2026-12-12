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
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_created[i]);
                }
            }

            _created.Clear();
            Time.timeScale = 1f;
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
