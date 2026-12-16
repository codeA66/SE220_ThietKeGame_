using System.Collections.Generic;
using DeadCells.Combat;
using NUnit.Framework;
using UnityEngine;

namespace DeadCells.BossDeath.Tests
{
    public sealed class DeathActionSelectionTests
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
        }

        [Test]
        public void ChooseNextAction_WhenForcedActionSet_ReturnsAndClearsForcedAction()
        {
            DeathBossController boss = CreateStage3Boss(out _);
            boss.Context.Souls.StealSoul(6, Vector2.zero);
            boss.SetForcedActionForTests(DeathAction.BigScytheAttack);

            // ForcedAction takes precedence even over SoulLevel == 6
            Assert.AreEqual(DeathAction.BigScytheAttack, boss.ChooseNextAction(distanceToHero: 6f));
            Assert.AreEqual(DeathAction.None, boss.ForcedAction);
        }

        [Test]
        public void ChooseNextAction_WhenSoulLevelSix_PrioritizesSoulUltimateOverEverything()
        {
            DeathBossController boss = CreateStage3Boss(out _);
            boss.Context.Souls.StealSoul(6, Vector2.zero);
            Assert.IsTrue(boss.Context.Souls.IsFull);

            Assert.AreEqual(DeathAction.SoulUltimate, boss.ChooseNextAction(distanceToHero: 8f, randomInt: _ => 0));
        }

        [Test]
        public void ChooseNextAction_WhenScytheComboAndScytheThrowBothReady_ExcludesScytheThrow()
        {
            DeathBossController boss = CreateStage3Boss(out _);

            // In Stage 3 at close range (<= 4.5u), eligible ready skills are ScytheCombo (3), BigScytheAtkDown (2), SoulBlast (4) -> total 9; ScytheThrow excluded!
            var seen = new HashSet<DeathAction>();
            for (int r = 0; r < 9; r++)
            {
                int captured = r;
                seen.Add(boss.ChooseNextAction(distanceToHero: 3.0f, randomInt: _ => captured));
            }

            CollectionAssert.Contains(seen, DeathAction.ScytheCombo);
            CollectionAssert.Contains(seen, DeathAction.BigScytheAttack);
            CollectionAssert.Contains(seen, DeathAction.SoulBlast);
            CollectionAssert.DoesNotContain(seen, DeathAction.ScytheThrow,
                "ScytheThrow must be excluded when ScytheCombo is unlocked and off cooldown (Death.hx else-if rule).");

            // Once ScytheCombo goes on cooldown, ScytheThrow enters the pool
            boss.Context.PutSkillOnCooldown(DeathSkillId.ScytheCombo, 10f);
            var seenWhileComboCooling = new HashSet<DeathAction>();
            for (int r = 0; r < 9; r++)
            {
                int captured = r;
                seenWhileComboCooling.Add(boss.ChooseNextAction(distanceToHero: 3.0f, randomInt: _ => captured));
            }

            CollectionAssert.Contains(seenWhileComboCooling, DeathAction.ScytheThrow);
        }

        [Test]
        public void ChooseNextAction_SoulShotOnlyEligibleWhenDistanceGreaterThan4Point5Units()
        {
            DeathBossController boss = CreateStage3Boss(out _);
            boss.Context.PutSkillOnCooldown(DeathSkillId.ScytheCombo, 10f);
            boss.Context.PutSkillOnCooldown(DeathSkillId.ScytheThrow, 10f);
            boss.Context.PutSkillOnCooldown(DeathSkillId.BigScytheAtkDown, 10f);
            boss.Context.PutSkillOnCooldown(DeathSkillId.SoulBlast, 10f);

            // Only SoulShot is off cooldown: excluded at 4.49u and exact 4.50u, eligible at 4.51u
            Assert.AreEqual(DeathAction.None, boss.ChooseNextAction(distanceToHero: 4.49f));
            Assert.AreEqual(DeathAction.None, boss.ChooseNextAction(distanceToHero: 4.50f));
            Assert.AreEqual(DeathAction.SoulShot, boss.ChooseNextAction(distanceToHero: 4.51f));
        }

        [Test]
        public void DeathMovementMotor_HoverHero_ClampsCenterYBetweenFloorPlus2Point5AndFloorPlus4Point8_AndMatches21UpsMvFly()
        {
            BossDeathData data = ScriptableObject.CreateInstance<BossDeathData>();
            _created.Add(data);
            var motor = new DeathMovementMotor(data, new Vector2(0f, 3.5f));

            const float floorY = 0f;
            const float leftX = -12.75f;
            const float rightX = 12.75f;

            // Step HoverHero across low, normal, and high hero head heights (y = -2, 0, +8)
            float[] heroHeights = { -2f, 0f, 8f };
            for (int h = 0; h < heroHeights.Length; h++)
            {
                motor.BeginHoverHero();
                for (int i = 0; i < 120; i++)
                {
                    motor.Step(0.02f, new Vector2(0f, heroHeights[h]), floorY, leftX, rightX);
                    Assert.GreaterOrEqual(motor.Position.y, floorY + 2.5f - 1e-4f);
                    Assert.LessOrEqual(motor.Position.y, floorY + 4.8f + 1e-4f);
                    Assert.GreaterOrEqual(motor.Position.x, leftX - 1e-4f);
                    Assert.LessOrEqual(motor.Position.x, rightX + 1e-4f);
                }
            }

            // Entering skill charge immediately resets friction from 0.97 to 0.7 so HoverHero inertia damps out fast
            // (0.50s = 25 ticks at 50 Hz = 15 ticks at 30 Hz: 10 * 0.7^15 = 0.04748 u/s vs 6.33 u/s at 0.97 friction)
            motor.SetVelocityForTests(new Vector2(10f, 0f));
            motor.ResetForSkillCharge();
            Assert.AreEqual(0.7f, motor.ActiveFriction, 1e-5f);
            for (int i = 0; i < 25; i++)
            {
                motor.Step(0.02f, Vector2.zero, floorY, leftX, rightX);
            }

            Assert.AreEqual(10f * Mathf.Pow(0.7f, 15f), motor.Velocity.x, 1e-4f);
            Assert.Less(Mathf.Abs(motor.Velocity.x), 0.1f, "0.7 friction reset must rapidly damp HoverHero drift during skill charge.");

            // Non-linear MvFly Constant speed=7.0 (ScytheCombo) converges to exact 21.0 u/s across both 30 Hz and 50 Hz steps, and snaps at <= 0.25u
            motor.SnapTo(new Vector2(-12f, 3.0f));
            motor.MoveConstantTo(new Vector2(200f, 3.0f), moveSpeed: 7.0f, speedMultiplier: 1.0f);
            for (int i = 0; i < 60; i++)
            {
                motor.Step(0.02f, Vector2.zero, floorY, -500f, 500f);
            }

            Assert.AreEqual(21.0f, motor.Velocity.x, 0.01f, "50 Hz MvFly Constant speed=7.0 must match Dead Cells 21.0 u/s.");

            // Arrival snap at <= 0.25u (8 px)
            motor.SnapTo(new Vector2(9.80f, 3.0f));
            motor.MoveConstantTo(new Vector2(10.0f, 3.0f), moveSpeed: 2.5f, speedMultiplier: 1.0f);
            motor.Step(0.02f, Vector2.zero, floorY, leftX, rightX);
            Assert.IsTrue(motor.HasArrived);
            Assert.AreEqual(new Vector2(10.0f, 3.0f), motor.Position);
            Assert.AreEqual(Vector2.zero, motor.Velocity);
        }

        [Test]
        public void DeathPhase0Roam_ClampsWaypointsToFloorPlus2Point5To4Point5_Pauses1To3Seconds_AndPicksTargetAtLeast3Point75UnitsAway()
        {
            BossDeathData data = ScriptableObject.CreateInstance<BossDeathData>();
            _created.Add(data);

            GameObject boundsGo = CreateObject("Phase0Bounds");
            DeathArenaBounds bounds = boundsGo.AddComponent<DeathArenaBounds>();
            bounds.ConfigureFallbackBounds(-12.75f, 12.75f, 0f, 15f);

            var waypoints = new Transform[4];
            Vector2[] rawPositions =
            {
                new Vector2(0.5f, 1.0f),    // too close (< 3.75u from x=0) and below floor+2.5
                new Vector2(-1.0f, 6.0f),   // too close (< 3.75u from x=0) and above floor+4.5
                new Vector2(6.0f, 1.2f),    // >= 3.75u away, Y must clamp up to 2.5
                new Vector2(-7.5f, 9.0f)    // >= 3.75u away, Y must clamp down to 4.5
            };
            for (int i = 0; i < rawPositions.Length; i++)
            {
                GameObject wp = CreateObject($"Waypoint_{i}");
                wp.transform.position = rawPositions[i];
                waypoints[i] = wp.transform;
            }

            bounds.Configure(null, null, null, null, null, null, null, waypoints, null);

            GameObject bossGo = CreateObject("Phase0Boss");
            bossGo.transform.position = new Vector3(0f, 3.5f, 0f);
            bossGo.AddComponent<Health>();

            DeathBossController boss = bossGo.AddComponent<DeathBossController>();
            boss.AutoStepInUnityLifecycle = false;
            boss.RandomRange = (min, max) => (min + max) * 0.5f;
            boss.InitializeForTests(data, bounds);
            boss.BeginCombat();

            var roam = boss.ActiveState as DeathPhase0RoamState;
            Assert.IsNotNull(roam);
            Assert.GreaterOrEqual(Vector2.Distance(new Vector2(0f, 3.5f), roam.CurrentDestination), 3.75f - 1e-3f);
            Assert.GreaterOrEqual(roam.CurrentDestination.y, 2.5f - 1e-4f);
            Assert.LessOrEqual(roam.CurrentDestination.y, 4.5f + 1e-4f);

            // Step until arrival, then verify 1.0-3.0s pause window (midpoint 2.0s from deterministic RandomRange)
            int guard = 0;
            while (!roam.IsPaused && guard++ < 400)
            {
                boss.Tick(0.02f);
                boss.FixedTick(0.02f);
                Assert.GreaterOrEqual(boss.Context.Motor.Position.y, 2.5f - 1e-4f);
                Assert.LessOrEqual(boss.Context.Motor.Position.y, 4.5f + 1e-4f);
            }

            Assert.IsTrue(roam.IsPaused, "Phase0Roam must enter pause window upon reaching waypoint.");
            Assert.That(roam.PauseRemaining, Is.InRange(1.0f, 3.0f));
        }

        private DeathBossController CreateStage3Boss(out BossDeathData data)
        {
            data = ScriptableObject.CreateInstance<BossDeathData>();
            _created.Add(data);

            GameObject boundsGo = CreateObject("Stage3Bounds");
            DeathArenaBounds bounds = boundsGo.AddComponent<DeathArenaBounds>();
            bounds.ConfigureFallbackBounds(-12.75f, 12.75f, 0f, 15f);

            GameObject bossGo = CreateObject("Stage3Boss");
            bossGo.transform.position = new Vector3(0f, 3.5f, 0f);
            bossGo.AddComponent<Health>();

            DeathBossController boss = bossGo.AddComponent<DeathBossController>();
            boss.AutoStepInUnityLifecycle = false;
            float now = 10f;
            boss.Clock = () => now;
            boss.InitializeForTests(data, bounds);
            boss.BeginCombat();
            boss.SetStageForTests(3, clearForcedAction: true);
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
