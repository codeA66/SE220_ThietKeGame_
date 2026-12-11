using System.Collections.Generic;
using DeadCells.Combat;
using NUnit.Framework;
using UnityEngine;

namespace DeadCells.BossDeath.Tests
{
    public sealed class DeathEscalationTests
    {
        private readonly List<Object> _created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            BossDamagePopup.ClearPoolForTests();
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                {
                    Object.DestroyImmediate(_created[i]);
                }
            }

            _created.Clear();
            Time.timeScale = 1f;
        }

        [Test]
        public void Escalation_TransitionsThroughFourStagesAt80_60_30PercentHp_WithForcedActions()
        {
            DeathBossController boss = CreateBoss(maxHealth: 1000, out BossDeathData _, out GameObject bossGo);
            boss.BeginCombat();

            Assert.AreEqual(0, boss.CurrentStage);
            Assert.AreEqual(DeathAction.None, boss.ForcedAction);
            Assert.IsInstanceOf<DeathPhase0RoamState>(boss.ActiveState);

            // 1000 -> 801 (80.1%): remains in Stage 0
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(199, 1, 0f, 0f, false, bossGo)));
            Assert.AreEqual(801, boss.Health.Current);
            Assert.AreEqual(0, boss.CurrentStage);
            Assert.AreEqual(DeathAction.None, boss.ForcedAction);

            // 801 -> 800 (exact 80.0% <= threshold): escalates to Stage 1 with ScytheThrow forced action
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(1, 1, 0f, 0f, false, bossGo)));
            Assert.AreEqual(800, boss.Health.Current);
            Assert.AreEqual(1, boss.CurrentStage);
            Assert.AreEqual(DeathAction.ScytheThrow, boss.ForcedAction);
            Assert.IsInstanceOf<DeathStageScreamState>(boss.ActiveState);

            // Advance past 1.1s scream lock and consume forced action
            boss.Tick(1.15f);
            Assert.IsInstanceOf<DeathActionSelectState>(boss.ActiveState);
            Assert.AreEqual(DeathAction.ScytheThrow, boss.ChooseNextAction(distanceToHero: 5f));
            Assert.AreEqual(DeathAction.None, boss.ForcedAction);

            // 800 -> 600 (exact 60.0% <= threshold): escalates to Stage 2 with BigScytheAttack forced action
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(200, 1, 0f, 0f, false, bossGo)));
            Assert.AreEqual(600, boss.Health.Current);
            Assert.AreEqual(2, boss.CurrentStage);
            Assert.AreEqual(DeathAction.BigScytheAttack, boss.ForcedAction);
            Assert.IsInstanceOf<DeathStageScreamState>(boss.ActiveState);

            boss.Tick(1.15f);
            Assert.AreEqual(DeathAction.BigScytheAttack, boss.ChooseNextAction(distanceToHero: 5f));

            // 600 -> 300 (exact 30.0% <= threshold): escalates to Stage 3 with ScytheCombo forced action
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(300, 1, 0f, 0f, false, bossGo)));
            Assert.AreEqual(300, boss.Health.Current);
            Assert.AreEqual(3, boss.CurrentStage);
            Assert.AreEqual(DeathAction.ScytheCombo, boss.ForcedAction);
            Assert.IsInstanceOf<DeathStageScreamState>(boss.ActiveState);

            // Lethal hit (300 -> <= 0): clamps HP to 1 BEFORE firing PhaseCompleted, updates bound BossHealthBarHud to 1,
            // suppresses Died, and raises PhaseCompleted strictly once even under duplicate bypass lethal hits.
            GameObject hudGo = CreateObject("LethalHudCheck");
            var hudGroup = hudGo.AddComponent<CanvasGroup>();
            var fillGo = new GameObject("Fill", typeof(RectTransform));
            _created.Add(fillGo);
            var trailGo = new GameObject("Trail", typeof(RectTransform));
            _created.Add(trailGo);
            var valueGo = new GameObject("Value", typeof(RectTransform), typeof(UnityEngine.UI.Text));
            _created.Add(valueGo);
            var valueText = valueGo.GetComponent<UnityEngine.UI.Text>();
            var bossHud = hudGo.AddComponent<BossHealthBarHud>();
            bossHud.Configure(hudGroup, fillGo.GetComponent<RectTransform>(), trailGo.GetComponent<RectTransform>(), null, valueText);
            bossHud.Bind(boss.Health, "Death");

            int diedCount = 0;
            int phaseCompletedCount = 0;
            int observedHpInsidePhaseCompleted = -1;
            string observedHudTextBeforeUnbind = null;
            boss.Health.Died += _ => diedCount++;
            boss.PhaseCompleted += phase =>
            {
                phaseCompletedCount++;
                observedHpInsidePhaseCompleted = phase.Health.Current;
                observedHudTextBeforeUnbind = valueText.text;
                bossHud.Unbind();
            };

            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(500, 1, 0f, 0f, true, bossGo)));
            Assert.AreEqual(1, boss.Health.Current);
            Assert.AreEqual(1, observedHpInsidePhaseCompleted,
                "PhaseCompleted subscribers must observe Health.Current == 1 (never stale pre-hit HP).");
            Assert.AreEqual("1 / 1000", observedHudTextBeforeUnbind,
                "Bound BossHealthBarHud must update to 1 / Max BEFORE PhaseCompleted unbinds it.");
            Assert.AreEqual(0, diedCount);
            Assert.AreEqual(1, phaseCompletedCount);

            // Duplicate lethal hit (both normal AND bypassDamageFilter/bypassInvulnerability) never double-fires PhaseCompleted
            Assert.IsFalse(boss.Health.TakeDamage(new DamageInfo(500, 1, 0f, 0f, true, bossGo)));
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(
                amount: 999,
                direction: 1,
                knockback: 0f,
                stun: 0f,
                isCritical: true,
                source: bossGo,
                bypassDamageFilter: true,
                bypassInvulnerability: true)));
            Assert.AreEqual(1, boss.Health.Current);
            Assert.AreEqual(0, diedCount);
            Assert.AreEqual(1, phaseCompletedCount);
        }

        [Test]
        public void CanLevelUp_ReturnsFalse_WhenChargingActionOrCinematicActiveOrPhaseCompleted()
        {
            DeathBossController boss = CreateBoss(maxHealth: 1000, out _, out GameObject bossGo);
            boss.BeginCombat();

            // Put HP below 80% while charging a skill -> escalation deferred
            boss.Context.IsChargingSkill = true;
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(250, 1, 0f, 0f, false, bossGo)));
            Assert.AreEqual(750, boss.Health.Current);
            Assert.IsFalse(boss.CanLevelUp());
            Assert.AreEqual(0, boss.CurrentStage);

            // Also blocked when CurrentAction != None or IsCinematicActive
            boss.Context.IsChargingSkill = false;
            boss.SetCurrentAction(DeathAction.SoulBlast);
            Assert.IsFalse(boss.CanLevelUp());

            boss.SetCurrentAction(DeathAction.None);
            boss.Context.IsCinematicActive = true;
            Assert.IsFalse(boss.CanLevelUp());

            // Once gates clear, CanLevelUp becomes true and Tick triggers Stage 1 escalation
            boss.Context.IsCinematicActive = false;
            Assert.IsTrue(boss.CanLevelUp());
            boss.Tick(0.02f);
            Assert.AreEqual(1, boss.CurrentStage);

            // After lethal interception, CanLevelUp stays permanently false
            boss.Tick(1.2f);
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(2000, 1, 0f, 0f, false, bossGo)));
            Assert.IsFalse(boss.CanLevelUp());
        }

        [Test]
        public void StageScreamState_LocksAiFor1Point1Seconds_ResetsMoveAndSuperArmor_AndDestroysActiveScythe()
        {
            DeathBossController boss = CreateBoss(maxHealth: 1000, out _, out GameObject bossGo);
            boss.BeginCombat();

            GameObject mockScythe = CreateObject("MockActiveScythe");
            GameObject mockSickle = CreateObject("MockStage0Sickle");
            boss.Context.RegisterActiveScythe(mockScythe);
            boss.Context.RegisterActiveSickle(mockSickle);

            // Simulate HoverHero 0.97 friction prior to stage transition
            boss.Context.Motor.BeginHoverHero();
            Assert.AreEqual(0.97f, boss.Context.Motor.ActiveFriction, 1e-4f);

            // Trigger Stage 1 scream
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(220, 1, 0f, 0f, false, bossGo)));
            Assert.IsInstanceOf<DeathStageScreamState>(boss.ActiveState);
            Assert.AreEqual(0.7f, boss.Context.Motor.ActiveFriction, 1e-4f, "StageScream must reset flight friction to 0.7.");
            Assert.IsTrue(boss.HasSuperArmor, "StageScream holds Super-Armor while screaming so stun cannot skip scream.");
            Assert.IsTrue(mockScythe == null, "Active scythe must be destroyed upon entering StageScream.");
            Assert.IsTrue(mockSickle == null, "Remaining Stage 0 sickles must be destroyed upon leaving Stage 0.");

            // Still locked at 1.0s
            boss.Tick(1.0f);
            Assert.IsInstanceOf<DeathStageScreamState>(boss.ActiveState);

            // Exits scream at > 1.1s and clears Super-Armor
            boss.Tick(0.15f);
            Assert.IsInstanceOf<DeathActionSelectState>(boss.ActiveState);
            Assert.IsFalse(boss.HasSuperArmor, "Super-Armor must reset to false when StageScream ends.");
        }

        [Test]
        public void StunDiminishingReturns_MatchesEntityHxLinearDecay_ImmuneOnThirdHitWithin10Seconds()
        {
            DeathBossController boss = CreateBoss(maxHealth: 1000, out _, out _);
            float now = 0f;
            boss.Clock = () => now;
            boss.BeginCombat();

            // Advance to Stage 1 idle so boss is not in StageScream
            boss.Context.IsChargingSkill = true;
            bool interrupted = false;
            boss.Context.ActiveSkillInterruptCallback = () => interrupted = true;

            // Hit 1 at t = 0s: factor 1.0 * (1 - 0.9) = 0.1x -> 2.0s raw => 0.20s effective; window [0, 10]
            float stun1 = boss.TryApplyStun(2.0f);
            Assert.AreEqual(0.20f, stun1, 1e-4f);
            Assert.IsTrue(interrupted, "Valid stun must invoke active skill interrupt callback.");
            Assert.IsInstanceOf<DeathStunnedState>(boss.ActiveState);

            boss.Tick(0.25f);
            Assert.IsNotInstanceOf<DeathStunnedState>(boss.ActiveState);

            // Hit 2 at t = 4s: factor 0.5 * 0.1 = 0.05x -> 2.0s raw => 0.10s effective; resets window to t = 14s
            now = 4.0f;
            float stun2 = boss.TryApplyStun(2.0f);
            Assert.AreEqual(0.10f, stun2, 1e-4f);
            boss.Tick(0.15f);

            // Hit 3 at t = 8s (< 14s): immune (factor 0.0) and MUST NOT reset window beyond t = 14s
            now = 8.0f;
            float stun3 = boss.TryApplyStun(2.0f);
            Assert.AreEqual(0f, stun3, 1e-5f);
            Assert.IsNotInstanceOf<DeathStunnedState>(boss.ActiveState);

            // Still immune at t = 13.9s (proving Hit 2's 10s reset moved expiry to 14.0s)
            now = 13.9f;
            Assert.AreEqual(0f, boss.TryApplyStun(2.0f), 1e-5f);

            // Window expired at t = 14.1s: resets back to Hit 1 factor 1.0 -> 0.20s effective
            now = 14.1f;
            float stun4 = boss.TryApplyStun(2.0f);
            Assert.AreEqual(0.20f, stun4, 1e-4f);
        }

        private DeathBossController CreateBoss(int maxHealth, out BossDeathData data, out GameObject bossGo)
        {
            data = ScriptableObject.CreateInstance<BossDeathData>();
            _created.Add(data);
            data.SetEditorCombatStats(
                maxHealth,
                1f,
                new Color32(237, 251, 255, 255),
                new Color32(115, 242, 255, 255),
                new Color32(88, 48, 120, 255));

            GameObject boundsGo = CreateObject("TestArenaBounds");
            DeathArenaBounds bounds = boundsGo.AddComponent<DeathArenaBounds>();
            bounds.ConfigureFallbackBounds(-12.75f, 12.75f, 0f, 15f);

            bossGo = CreateObject("TestBossDeath");
            bossGo.transform.position = new Vector3(0f, 3.5f, 0f);
            bossGo.AddComponent<Health>();

            GameObject visualGo = CreateObject("Visual");
            visualGo.transform.SetParent(bossGo.transform, false);
            visualGo.transform.localPosition = new Vector3(0f, -2.0625f, 0f);
            visualGo.AddComponent<SpriteRenderer>();

            DeathBossController boss = bossGo.AddComponent<DeathBossController>();
            boss.AutoStepInUnityLifecycle = false;
            boss.InitializeForTests(data, bounds);
            return boss;
        }

        private GameObject CreateObject(string name)
        {
            var go = new GameObject(name);
            _created.Add(go);
            return go;
        }
    }
}
