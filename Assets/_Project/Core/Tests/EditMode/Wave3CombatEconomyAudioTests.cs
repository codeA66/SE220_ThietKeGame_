using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.Enemies;
using DeadCells.Enemies.States;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.Player.StateMachine;
using DeadCells.Player.StateMachine.States;
using DeadCells.VFX;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace DeadCells.Core.Tests
{
    /// <summary>
    /// Wave 3 EditMode verification suite covering Rally pool &amp; HUD, Player damage popup bridge,
    /// 1.6x crit &amp; Perfect Dodge counter payoff, Enemy partial cooldown / diminishing stun / poise break /
    /// Grenadier LoS, Wave 2 P2 parity, Wallet/MenuPauseState hygiene, and Wave 3 Audio assets &amp; routing.
    /// </summary>
    public sealed class Wave3CombatEconomyAudioTests
    {
        private const int GroundLayer = 6;
        private const int PlayerLayer = 7;
        private const int EnemyLayer = 8;
        private const int OneWayLayer = 9;
        private const int ClimbableLayer = 10;

        private const string PlayerConfigPath = "Assets/_Project/Features/Player/Data/PlayerMovementConfig.asset";
        private const string StartSwordPath = "Assets/_Project/Features/Combat/Data/Weapon_StartSword.asset";
        private const string StartBowPath = "Assets/_Project/Features/Combat/Data/Bow_StartBow.asset";
        private const string PlayerArrowPrefabPath = "Assets/_Project/Features/Player/Prefabs/Projectile_PlayerArrow.prefab";
        private const string PlayerControllerPath = "Assets/_Project/Features/Player/Animations/Player.controller";
        private const string ZombieControllerPath = "Assets/_Project/Features/Enemies/Animations/zombie/zombie.controller";
        private const string GrenadierDataPath = "Assets/_Project/Features/Enemies/Data/Enemy_Grenadier.asset";
        private const string VfxRecolorSourcePath = "Assets/_Project/Features/VFX/Scripts/VfxRecolor.cs";
        private const string PrewarmShadersPath = "Assets/_Project/Settings/PrewarmShaders.shadervariants";
        private const string GraphicsSettingsPath = "ProjectSettings/GraphicsSettings.asset";
        private const string SpriteLitDefaultShaderName = "Universal Render Pipeline/2D/Sprite-Lit-Default";

        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();

        private sealed class TestChargeExecuteAttackState : EnemyAttackStateBase
        {
            public bool ExecuteStarted { get; private set; }

            public TestChargeExecuteAttackState(EnemyContext context, EnemyStateMachine machine, int skillIndex)
                : base(context, machine, skillIndex)
            {
            }

            protected override void OnExecuteStart() => ExecuteStarted = true;

            protected override bool ExecuteTick() => ExecuteTime >= 0.25f;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                    UnityEngine.Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();

            DamagePopup.ClearPoolForTests();
            VfxRecolor.ClearCacheAndDestroy();
            MenuPauseState.ResetOnSingleSceneLoad();
            Wallet.Reset();
            CombatAudioHub.SetUnscaledClockOverrideForTests(null);
            CombatAudioHub.SetProceduralAmbientEnabled(true);
            AudioSettingsService.ResetStaticState();
            AudioSettingsService.ResetDefaults(savePrefs: false);
            Time.timeScale = 1f;
        }

        // ==================== 1. Rally Pool + HUD ====================

        [Test]
        public void RallyPool_OptInPlayerAccumulates80Percent_DrivesHud_RecoversOnHit_PausesAndDecays_AndClearsOnDeathOrRestore()
        {
            var root = Track(new GameObject("__Wave3RallyPositiveTest"));
            var health = root.AddComponent<Health>();
            health.RallyEnabled = true;
            health.Initialize(100, 0f);

            var hudContainer = Track(new GameObject("BarParent", typeof(RectTransform)));
            var trailGo = Track(new GameObject("TrailFill", typeof(RectTransform)));
            trailGo.transform.SetParent(hudContainer.transform, false);
            var fillGo = Track(new GameObject("Fill", typeof(RectTransform)));
            fillGo.transform.SetParent(hudContainer.transform, false);

            var view = hudContainer.AddComponent<HealthBarView>();
            SetPrivateField(view, "_fill", fillGo.GetComponent<RectTransform>());
            SetPrivateField(view, "_trailFill", trailGo.GetComponent<RectTransform>());

            var hud = hudContainer.AddComponent<PlayerHealthHud>();
            SetPrivateField(hud, "_health", health);
            SetPrivateField(hud, "_view", view);
            InvokePrivateMethod(hud, "OnEnable");

            Assert.AreEqual(1f, view.CurrentFillFraction, 1e-4f);
            Assert.AreEqual(0f, view.RallyFillFraction, 1e-4f);

            // Non-lethal 30 damage -> 70 HP, 80% (24) in RallyPool, combined RallyFraction = 0.94.
            Assert.IsTrue(health.TakeDamage(new DamageInfo(30, -1, 0f, 0f, false, null)));
            Assert.AreEqual(70, health.Current);
            Assert.AreEqual(24f, health.RallyPool, 1e-3f, "80% of non-lethal damage must enter RallyPool.");
            Assert.AreEqual(0.94f, health.RallyFraction, 1e-3f);
            Assert.Greater(view.RallyFillFraction, view.CurrentFillFraction,
                "PlayerHealthHud must push RallyFillFraction > CurrentFillFraction to HealthBarView.");
            Assert.AreEqual(0.94f, view.RallyFillFraction, 1e-3f);

            // RecoverRallyFromHit (non-crit cap 12% of Max = 12): heals 12 (70 -> 82), reduces RallyPool 24 -> 12.
            int healedLight = health.RecoverRallyFromHit(25, isCritical: false);
            Assert.AreEqual(12, healedLight, "Non-crit rally recovery must cap at 12% of Max HP.");
            Assert.AreEqual(82, health.Current);
            Assert.AreEqual(12f, health.RallyPool, 1e-3f);
            Assert.AreEqual(0.94f, view.RallyFillFraction, 1e-3f);
            Assert.Greater(view.RallyFillFraction, view.CurrentFillFraction);

            // RecoverRallyFromHit (crit cap 20% of Max = 20, bounded by remaining 12 pool): heals 12 (82 -> 94), pool -> 0.
            int healedCrit = health.RecoverRallyFromHit(40, isCritical: true);
            Assert.AreEqual(12, healedCrit);
            Assert.AreEqual(94, health.Current);
            Assert.AreEqual(0f, health.RallyPool, 1e-4f);
            Assert.AreEqual(0f, view.RallyFillFraction, 1e-4f);

            // Accumulate fresh rally pool (damage 30 -> 64 HP, 24 RallyPool) to test pause & decay cadence.
            Assert.IsTrue(health.TakeDamage(new DamageInfo(30, -1, 0f, 0f, false, null)));
            Assert.AreEqual(24f, health.RallyPool, 1e-3f);

            // Pause freezes TickRally completely.
            MenuPauseState.Acquire();
            try
            {
                health.TickRally(2.0f);
                Assert.AreEqual(24f, health.RallyPool, 1e-3f, "TickRally must pause while MenuPauseState.IsPaused.");
            }
            finally
            {
                MenuPauseState.Release();
            }

            // Within 0.50s grace -> no decay.
            health.TickRally(0.49f);
            Assert.AreEqual(24f, health.RallyPool, 1e-3f, "RallyPool must hold during the 0.50s grace window.");

            // Pass remaining 0.01s grace + one 0.30s tick -> loses 8% of Max (8.0) -> 16.0.
            health.TickRally(0.01f + Health.RallyLossTickSeconds);
            Assert.AreEqual(16f, health.RallyPool, 1e-3f, "RallyPool must decay 8% of Max per 0.30s tick after grace.");

            // RestoreFull clears rally cleanly.
            health.RestoreFull();
            Assert.AreEqual(100, health.Current);
            Assert.AreEqual(0f, health.RallyPool, 1e-4f);
            Assert.AreEqual(0f, health.RallyFraction, 1e-4f);
            Assert.AreEqual(0f, view.RallyFillFraction, 1e-4f);

            // Lethal damage clears rally cleanly.
            Assert.IsTrue(health.TakeDamage(new DamageInfo(20, -1, 0f, 0f, false, null)));
            Assert.AreEqual(16f, health.RallyPool, 1e-3f);
            Assert.IsTrue(health.TakeDamage(new DamageInfo(500, -1, 0f, 0f, false, null)));
            Assert.IsFalse(health.IsAlive);
            Assert.AreEqual(0f, health.RallyPool, 1e-4f);
            Assert.AreEqual(0f, health.RallyFraction, 1e-4f);
            Assert.AreEqual(0f, view.RallyFillFraction, 1e-4f);

            InvokePrivateMethod(hud, "OnDisable");
        }

        [Test]
        public void RallyPool_DisabledByDefault_NeverAccumulatesForEnemiesOrWalls()
        {
            var enemyGo = Track(new GameObject("__Wave3RallyNegativeEnemy"));
            var health = enemyGo.AddComponent<Health>();
            health.Initialize(100, 0f);

            Assert.IsFalse(health.RallyEnabled, "Health.RallyEnabled must default to false for enemies/walls.");
            Assert.IsTrue(health.TakeDamage(new DamageInfo(35, 1, 0f, 0f, false, null)));
            Assert.AreEqual(65, health.Current);
            Assert.AreEqual(0f, health.RallyPool, 1e-4f, "Default Health must never accumulate RallyPool.");
            Assert.AreEqual(0f, health.RallyFraction, 1e-4f);
            Assert.AreEqual(0, health.RecoverRallyFromHit(30, isCritical: true));
            Assert.AreEqual(65, health.Current);

            // Disabling RallyEnabled after opt-in clears any active pool.
            health.RallyEnabled = true;
            Assert.IsTrue(health.TakeDamage(new DamageInfo(20, 1, 0f, 0f, false, null)));
            Assert.Greater(health.RallyPool, 0f);
            health.RallyEnabled = false;
            Assert.AreEqual(0f, health.RallyPool, 1e-4f);
            Assert.AreEqual(0f, health.RallyFraction, 1e-4f);
        }

        // ==================== 2. Player Damage Popup Bridge ====================

        [Test]
        public void PlayerDamagePopupBridge_EnsureBridgeRegistered_SpawnsRedMinusPopup_AndClearsPoolCleanly()
        {
            DamagePopup.ClearPoolForTests();
            DamagePopup.EnsureBridgeRegistered();

            CombatFeedbackBus.EmitPlayerDamagePopup(new Vector3(2f, 3f, 0f), 15, -1);

            DamagePopup[] activePopups = UnityEngine.Object.FindObjectsByType<DamagePopup>(FindObjectsInactive.Exclude);
            Assert.AreEqual(1, activePopups.Length, "EmitPlayerDamagePopup must spawn exactly one active DamagePopup.");

            TextMesh textMesh = activePopups[0].GetComponent<TextMesh>();
            Assert.IsNotNull(textMesh, "DamagePopup must carry a TextMesh component.");
            Assert.AreEqual("-15", textMesh.text, "Player damage popup must display '-15'.");
            Assert.GreaterOrEqual(textMesh.color.r, 0.95f, "Player damage popup must be red (#FF3030).");
            Assert.LessOrEqual(textMesh.color.g, 0.25f, "Player damage popup green channel must be low.");
            Assert.LessOrEqual(textMesh.color.b, 0.25f, "Player damage popup blue channel must be low.");

            // Negative control: non-positive amount must be ignored.
            CombatFeedbackBus.EmitPlayerDamagePopup(new Vector3(2f, 3f, 0f), 0, 1);
            CombatFeedbackBus.EmitPlayerDamagePopup(new Vector3(2f, 3f, 0f), -5, 1);
            Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<DamagePopup>(FindObjectsInactive.Exclude).Length,
                "Non-positive damage values must not spawn popups.");

            DamagePopup.ClearPoolForTests();
            Assert.AreEqual(0, UnityEngine.Object.FindObjectsByType<DamagePopup>(FindObjectsInactive.Include).Length,
                "ClearPoolForTests must destroy all active and pooled DamagePopup instances.");
        }

        // ==================== 3. 1.6x Crit + Perfect Dodge Counter Payoff ====================

        [Test]
        public void CritMultiplierAndPerfectDodgeCounter_SwordAndBowApply1_6xOnCounter_ResetRollCooldown_AndConsumeOnce()
        {
            WeaponData sword = AssetDatabase.LoadAssetAtPath<WeaponData>(StartSwordPath);
            BowWeaponData bowData = AssetDatabase.LoadAssetAtPath<BowWeaponData>(StartBowPath);
            Assert.IsNotNull(sword, $"Missing '{StartSwordPath}'.");
            Assert.IsNotNull(bowData, $"Missing '{StartBowPath}'.");
            Assert.AreEqual(1.6f, WeaponData.DefaultCritMultiplier, 1e-4f);
            Assert.AreEqual(1.6f, sword.CritDamageMultiplier, 1e-4f,
                "Weapon_StartSword.asset must define CritDamageMultiplier == 1.6f.");

            var root = Track(new GameObject("__Wave3CritAndDodgeTest"));
            CreateBox(root.transform, "Floor", GroundLayer, new Vector2(0f, -0.5f), new Vector2(20f, 1f));
            PlayerHarness harness = CreatePlayerHarness(root.transform, Vector2.zero);
            Health targetHealth = CreateEnemyTarget(root.transform, "DummyTarget", new Vector2(1.1f, 0f), 200);
            DamageInfo lastTargetDamage = default;
            targetHealth.Damaged += info => lastTargetDamage = info;

            int critBusCount = 0;
            Action<Vector3, bool> onCrit = (_, __) => critBusCount++;
            CombatFeedbackBus.PlayerCritLanded += onCrit;
            try
            {
                Physics2D.SyncTransforms();
                harness.Context.RefreshFrame();

                // Negative control: unbuffed non-crit Hit 1 stays unscaled (25) and emits zero crit events.
                WeaponData.Strike hit1 = sword.GetStrike(0);
                Assert.IsFalse(hit1.CanCrit, "Precondition: StartSword Hit 1 has CanCrit == false.");
                harness.Context.Combat.BeginSwing();
                int unbuffedHits = harness.Context.Combat.PerformStrike(hit1, 1);
                Assert.AreEqual(1, unbuffedHits);
                Assert.AreEqual(25, lastTargetDamage.Amount, "Unbuffed non-crit Hit 1 must deal exact base damage (25).");
                Assert.IsFalse(lastTargetDamage.IsCritical);
                Assert.AreEqual(0, critBusCount);

                // Negative control: TryRegisterPerfectDodge outside roll window fails.
                Assert.IsFalse(harness.Context.IsPerfectDodgeWindowOpen);
                Assert.IsFalse(harness.Context.TryRegisterPerfectDodge());
                Assert.IsFalse(harness.Context.HasPerfectDodgeCritBuff);

                // Positive: BeginRoll -> TryRegisterPerfectDodge opens 2.5s buff, sets _skipNextRollCooldown,
                // resets roll cooldown after EndRoll, and ConsumePerfectDodgeCritBuff consumes strictly once.
                harness.Context.BeginRoll();
                Assert.IsTrue(harness.Context.IsPerfectDodgeWindowOpen);
                Assert.IsTrue(harness.Context.TryRegisterPerfectDodge(), "Perfect dodge during roll window must succeed.");
                Assert.IsFalse(harness.Context.TryRegisterPerfectDodge(), "Second perfect dodge in same roll window must fail.");
                Assert.IsTrue(harness.Context.HasPerfectDodgeCritBuff, "Perfect dodge must open HasPerfectDodgeCritBuff.");
                Assert.IsTrue(GetPrivateField<bool>(harness.Context, "_skipNextRollCooldown"),
                    "Perfect dodge must set _skipNextRollCooldown to reset roll cooldown.");
                harness.Context.EndRoll();
                Assert.IsTrue(harness.Context.CanRoll, "EndRoll after Perfect Dodge must keep CanRoll == true immediately.");

                Assert.IsTrue(harness.Context.ConsumePerfectDodgeCritBuff(), "First ConsumePerfectDodgeCritBuff must return true.");
                Assert.IsFalse(harness.Context.HasPerfectDodgeCritBuff);
                Assert.IsFalse(harness.Context.ConsumePerfectDodgeCritBuff(), "Second ConsumePerfectDodgeCritBuff must return false.");

                // Positive (Sword Counter): Perfect Dodge -> PlayerAttackState Hit 1 upgrades to crit & deals 1.6x (40).
                targetHealth.RestoreFull();
                harness.Context.BeginRoll();
                Assert.IsTrue(harness.Context.TryRegisterPerfectDodge());
                harness.Context.EndRoll();
                Assert.IsTrue(harness.Context.HasPerfectDodgeCritBuff);

                SetInputProperty(harness.Input, nameof(PlayerInputReader.MoveX), 0f);
                SetInputProperty(harness.Input, nameof(PlayerInputReader.AttackPressed), false);
                SetInputProperty(harness.Input, nameof(PlayerInputReader.RollPressed), false);

                harness.Context.PendingComboIndex = 1;
                harness.Machine.ForceChangeState(harness.Machine.Attack);
                var attackState = (PlayerAttackState)harness.Machine.Current;
                float hitTime = hit1.HitFrame / 30f / (hit1.AnimSpeed > 0f ? hit1.AnimSpeed : 1f);
                attackState.Tick(hitTime + 0.01f);

                int expectedCounterSwordDamage = Mathf.RoundToInt(hit1.Damage * sword.CritDamageMultiplier);
                Assert.AreEqual(40, expectedCounterSwordDamage);
                Assert.IsFalse(harness.Context.HasPerfectDodgeCritBuff, "Sword counter swing must consume PerfectDodgeCritBuff.");
                Assert.IsTrue(lastTargetDamage.IsCritical, "Perfect Dodge sword counter must land as critical.");
                Assert.AreEqual(expectedCounterSwordDamage, lastTargetDamage.Amount,
                    "Perfect Dodge sword counter must multiply Hit 1 damage by 1.6x (25 -> 40).");
                Assert.AreEqual(1, critBusCount, "Critical sword counter must emit CombatFeedbackBus.PlayerCritLanded.");

                // Positive (Bow Counter): PlayerBow unbuffed vs Perfect Dodge critical shot (35 -> 56 = 1.6x).
                BowWeaponData.Shot shot1 = bowData.GetShot(0);
                int expectedBaseArrowDamage = shot1.Damage;
                int expectedCritArrowDamage = Mathf.RoundToInt(shot1.Damage * WeaponData.DefaultCritMultiplier);

                Assert.IsTrue(harness.Bow.TryFire(Vector2.zero, 1, false, shot1, isCritical: false));
                List<RecoverableArrow> activeArrows = GetPrivateField<List<RecoverableArrow>>(harness.Bow, "_activeArrows");
                Assert.AreEqual(1, activeArrows.Count, "Normal bow shot must spawn 1 active RecoverableArrow.");
                DamageInfo normalArrowDmg = GetPrivateField<DamageInfo>(activeArrows[0], "_damage");
                Assert.IsFalse(normalArrowDmg.IsCritical);
                Assert.AreEqual(expectedBaseArrowDamage, normalArrowDmg.Amount, "Normal bow shot must deal base damage.");

                // Reset bow cooldown deterministically and fire critical counter shot.
                SetPrivateField(harness.Bow, "_readyAt", float.NegativeInfinity);
                Assert.IsTrue(harness.Bow.TryFire(Vector2.zero, 1, false, shot1, isCritical: true));
                Assert.AreEqual(2, activeArrows.Count, "Critical bow shot must add a second active RecoverableArrow.");
                bool foundCritArrow = false;
                for (int i = 0; i < activeArrows.Count; i++)
                {
                    DamageInfo arrowDmg = GetPrivateField<DamageInfo>(activeArrows[i], "_damage");
                    if (arrowDmg.IsCritical)
                    {
                        foundCritArrow = true;
                        Assert.AreEqual(expectedCritArrowDamage, arrowDmg.Amount,
                            "Perfect Dodge critical bow shot must deal 1.6x damage.");
                    }
                }
                Assert.IsTrue(foundCritArrow, "Expected a critical RecoverableArrow spawned by PlayerBow.TryFire(..., isCritical: true).");
            }
            finally
            {
                harness.Bow.ResetShots();
                CombatFeedbackBus.PlayerCritLanded -= onCrit;
            }
        }

        // ==================== 4. Enemy Charge-Interrupt Partial CD, Diminishing Stun & Grenadier LoS ====================

        [Test]
        public void EnemyAttackStateBase_InterruptedChargeAppliesPartialCooldown_WhileCompletedExecuteAppliesFullCooldown()
        {
            var root = Track(new GameObject("__Wave3EnemyPartialCdTest"));
            LayerMask groundMask = (1 << GroundLayer) | (1 << OneWayLayer);
            LayerMask targetMask = 1 << PlayerLayer;

            var skills = new[]
            {
                new EnemyData.Skill(
                    kind: EnemyAttackKind.Melee,
                    chargeAnim: "AtkLoad",
                    executeAnim: "Atk",
                    charge: 0.5f,
                    cooldown: 4.0f,
                    recover: 0.2f),
                new EnemyData.Skill(
                    kind: EnemyAttackKind.Melee,
                    chargeAnim: "AtkLoad",
                    executeAnim: "Atk",
                    charge: 0.5f,
                    cooldown: 0.5f,
                    recover: 0.2f),
            };

            EnemyContext ctx = CreateEnemyContextHarness(root.transform, Vector2.zero, groundMask, targetMask, 100, skills);
            var machine = new EnemyStateMachine(ctx);

            // Case A: Interrupted Charge on 4.0s cooldown -> partial CD = 35% (1.40s), strictly less than full 4.0s.
            var longSkillState = new TestChargeExecuteAttackState(ctx, machine, 0);
            longSkillState.Enter();
            longSkillState.Tick(0.2f);
            Assert.IsFalse(longSkillState.ExecuteStarted, "Precondition: exit occurs before Execute starts.");
            float exitTimeA = Time.time;
            longSkillState.Exit();

            float[] readyTimes = GetPrivateField<float[]>(ctx, "_skillReadyTime");
            Assert.IsFalse(ctx.IsSkillReady(0), "Interrupted Charge must put skill on partial cooldown.");
            Assert.AreEqual(exitTimeA + 1.40f, readyTimes[0], 0.02f,
                "Interrupted Charge on 4.0s cooldown must set 35% partial cooldown (1.40s).");

            // Case B: Interrupted Charge on short 0.5s cooldown -> clamped to 0.35s minimum floor.
            var shortSkillState = new TestChargeExecuteAttackState(ctx, machine, 1);
            shortSkillState.Enter();
            shortSkillState.Tick(0.1f);
            float exitTimeB = Time.time;
            shortSkillState.Exit();
            Assert.AreEqual(exitTimeB + 0.35f, readyTimes[1], 0.02f,
                "Interrupted Charge partial cooldown must respect the 0.35s minimum floor.");

            // Case C: Completed Execute on 4.0s cooldown -> full 4.0s cooldown.
            readyTimes[0] = float.NegativeInfinity;
            longSkillState.Enter();
            longSkillState.Tick(0.55f);
            Assert.IsTrue(longSkillState.ExecuteStarted, "Precondition: skill must have entered Execute.");
            float exitTimeC = Time.time;
            longSkillState.Exit();
            Assert.AreEqual(exitTimeC + 4.0f, readyTimes[0], 0.02f,
                "Completed Execute must apply the full 4.0s skill cooldown.");
        }

        [Test]
        public void EnemyDiminishingStunAndPoise_FragileAlwaysStaggers_HeavyDiminishesToHyperArmor_AndPoiseBreakOverrides()
        {
            var root = Track(new GameObject("__Wave3EnemyPoiseTest"));
            LayerMask groundMask = (1 << GroundLayer) | (1 << OneWayLayer);
            LayerMask targetMask = 1 << PlayerLayer;
            var lightHit = new DamageInfo(15, 1, knockback: 4.0f, stun: 0f, isCritical: false, source: root);

            // Fragile mob (< 80 HP, e.g. Rat/Archer): always staggers with 1.0x scale and never gains hyper-armor.
            EnemyContext fragileCtx = CreateEnemyContextHarness(root.transform, Vector2.zero, groundMask, targetMask, 60);
            for (int hit = 0; hit < 5; hit++)
            {
                bool stunned = fragileCtx.TryConsumeHitStun(lightHit, 10f + hit * 0.25f, out float scale);
                Assert.IsTrue(stunned, $"Fragile mob (< 80 HP) must always stagger (hit #{hit + 1}).");
                Assert.AreEqual(1.0f, scale, 1e-4f);
            }
            Assert.IsFalse(fragileCtx.HasPoiseHyperArmor);

            // Heavy mob (>= 80 HP, e.g. Zombie/Shield/Grenadier): 1.0 -> 0.65 -> 0.35 -> false (hyper-armor).
            EnemyContext heavyCtx = CreateEnemyContextHarness(root.transform, new Vector2(4f, 0f), groundMask, targetMask, 100);
            SetPrivateField(heavyCtx.Data, "_hitStun", 0.30f);

            Assert.IsTrue(heavyCtx.TryConsumeHitStun(lightHit, 10.0f, out float s1));
            Assert.AreEqual(1.0f, s1, 1e-4f);

            Assert.IsTrue(heavyCtx.TryConsumeHitStun(lightHit, 10.3f, out float s2));
            Assert.AreEqual(0.65f, s2, 1e-4f);

            // Verify EnemyStunState scales _duration by LastStunScale (0.30 * 0.65 = 0.195s).
            heavyCtx.LastDamage = lightHit;
            var heavyMachine = new EnemyStateMachine(heavyCtx);
            var stunState = new EnemyStunState(heavyCtx, heavyMachine);
            stunState.Enter();
            float scaledDuration = GetPrivateField<float>(stunState, "_duration");
            Assert.AreEqual(0.30f * 0.65f, scaledDuration, 1e-3f,
                "EnemyStunState must scale HitStun duration by EnemyContext.LastStunScale.");

            Assert.IsTrue(heavyCtx.TryConsumeHitStun(lightHit, 10.6f, out float s3));
            Assert.AreEqual(0.35f, s3, 1e-4f);

            Assert.IsFalse(heavyCtx.TryConsumeHitStun(lightHit, 10.9f, out float s4),
                "4th consecutive light hit on heavy mob must trigger poise hyper-armor.");
            Assert.AreEqual(0f, s4, 1e-4f);
            Assert.IsFalse(heavyCtx.TryConsumeHitStun(lightHit, 11.4f, out float sDuringArmor),
                "Light hits during 1.2s hyper-armor window must not stagger.");
            Assert.AreEqual(0f, sDuringArmor, 1e-4f);

            // Override 1: Critical hit breaks poise hyper-armor and restores 1.0x stagger.
            var critHit = new DamageInfo(40, 1, knockback: 4.0f, stun: 0f, isCritical: true, source: root);
            Assert.IsTrue(heavyCtx.TryConsumeHitStun(critHit, 11.5f, out float sCrit));
            Assert.AreEqual(1.0f, sCrit, 1e-4f);

            // Re-enter hyper-armor, then Override 2: Explicit Stun > 0 breaks poise.
            Assert.IsTrue(heavyCtx.TryConsumeHitStun(lightHit, 12.0f, out _));
            Assert.IsTrue(heavyCtx.TryConsumeHitStun(lightHit, 12.2f, out _));
            Assert.IsTrue(heavyCtx.TryConsumeHitStun(lightHit, 12.4f, out _));
            Assert.IsFalse(heavyCtx.TryConsumeHitStun(lightHit, 12.6f, out _));
            var stunHit = new DamageInfo(15, 1, knockback: 2.0f, stun: 0.4f, isCritical: false, source: root);
            Assert.IsTrue(heavyCtx.TryConsumeHitStun(stunHit, 12.8f, out float sExplicitStun));
            Assert.AreEqual(1.0f, sExplicitStun, 1e-4f);

            // Re-enter hyper-armor, then Override 3: High knockback (>= 9.0f, Impact Sword Hit 2/3) breaks poise.
            Assert.IsTrue(heavyCtx.TryConsumeHitStun(lightHit, 14.0f, out _));
            Assert.IsTrue(heavyCtx.TryConsumeHitStun(lightHit, 14.2f, out _));
            Assert.IsTrue(heavyCtx.TryConsumeHitStun(lightHit, 14.4f, out _));
            Assert.IsFalse(heavyCtx.TryConsumeHitStun(lightHit, 14.6f, out _));
            var impactSwordHit = new DamageInfo(24, 1, knockback: EnemyContext.PoiseBreakKnockbackThreshold, stun: 0f, isCritical: false, source: root);
            Assert.IsTrue(heavyCtx.TryConsumeHitStun(impactSwordHit, 14.8f, out float sHighKb));
            Assert.AreEqual(1.0f, sHighKb, 1e-4f);
        }

        [Test]
        public void EnemyGrenadier_SeeThroughWallsDisabled_AndSolidWallBlocksSightAndGrenadeThrow()
        {
            EnemyData grenadierData = AssetDatabase.LoadAssetAtPath<EnemyData>(GrenadierDataPath);
            Assert.IsNotNull(grenadierData, $"Missing '{GrenadierDataPath}'.");
            Assert.IsFalse(grenadierData.SeeThroughWalls,
                "Enemy_Grenadier.asset must have SeeThroughWalls == false.");
            Assert.Greater(grenadierData.Skills.Length, 0);
            Assert.AreEqual(EnemyAttackKind.Grenade, grenadierData.Skills[0].Kind);

            var root = Track(new GameObject("__Wave3GrenadierLosTest"));
            LayerMask groundMask = (1 << GroundLayer) | (1 << OneWayLayer);
            LayerMask targetMask = 1 << PlayerLayer;

            // Tall solid wall at x = 3 blocking both direct sight and the +2.2f lob apex between x = 0 and x = 6.
            GameObject solidWall = CreateBox(root.transform, "TallSolidWall", GroundLayer, new Vector2(3f, 3.5f), new Vector2(0.8f, 10f));

            var playerGo = new GameObject("PlayerTarget");
            playerGo.transform.SetParent(root.transform);
            playerGo.layer = PlayerLayer;
            playerGo.transform.position = new Vector3(6f, 0f, 0f);

            var spawnerGo = new GameObject("ProjectileSpawner");
            spawnerGo.transform.SetParent(root.transform);
            var spawner = spawnerGo.AddComponent<ProjectileSpawner>();
            SetPrivateField(spawner, "_targets", targetMask);
            SetPrivateField(spawner, "_ground", groundMask);

            EnemyContext ctx = CreateEnemyContextHarnessWithData(root.transform, Vector2.zero, groundMask, targetMask, grenadierData);
            ctx.Player = playerGo.transform;
            ctx.Projectiles = spawner;
            ctx.Face(1);

            Physics2D.SyncTransforms();

            Vector2 from = new Vector2(0.3f, 1.4f);
            Vector2 to = new Vector2(6f, 0.8f);
            Assert.IsTrue(ctx.HasSolidWallBetween(from, to),
                "EnemyContext.HasSolidWallBetween must detect a solid Ground wall on the sightline.");
            Assert.IsFalse(ctx.CanSeePlayer(12f),
                "Grenadier with SeeThroughWalls == false must NOT see player through a solid wall.");

            // Negative control: Grenade throw while wall occludes both direct & lob paths spawns 0 grenades.
            var machine = new EnemyStateMachine(ctx);
            var grenadeState = new EnemyGrenadeAttackState(ctx, machine, 0);
            grenadeState.Enter();
            grenadeState.Tick(grenadierData.Skills[0].Charge + 0.01f);
            grenadeState.Tick(0.15f);
            Assert.AreEqual(0, spawner.GetComponentsInChildren<Projectile>(false).Length,
                "Grenadier must abort grenade throw when both direct and lob arcs are wall-occluded.");
            grenadeState.Exit();

            // Positive control: Removing the wall restores sight & spawns Skill.ProjectileCount (3) grenades.
            solidWall.SetActive(false);
            Physics2D.SyncTransforms();

            Assert.IsFalse(ctx.HasSolidWallBetween(from, to));
            Assert.IsTrue(ctx.CanSeePlayer(12f));

            grenadeState.Enter();
            grenadeState.Tick(grenadierData.Skills[0].Charge + 0.01f);
            grenadeState.Tick(0.15f);
            Assert.AreEqual(grenadierData.Skills[0].ProjectileCount, spawner.GetComponentsInChildren<Projectile>(false).Length,
                "Grenadier must spawn all configured grenades when LoS is unobstructed.");
            grenadeState.Exit();
        }

        // ==================== 5. Wave 2 P2 Parity ====================

        [Test]
        public void Wave2P2Parity_ContactShadowDefaultAlpha_ReadableVfxRecolorBlue_AndPrewarmSpriteLitDefault()
        {
            // 1. GroundedContactShadow2D.Configure defaults to 0.68f alpha.
            var shadowHost = Track(new GameObject("__Wave3ContactShadowParity"));
            var shadow = shadowHost.AddComponent<GroundedContactShadow2D>();
            Assert.AreEqual(0.68f, shadow.GroundedAlpha, 1e-4f,
                "GroundedContactShadow2D serialized default GroundedAlpha must be 0.68f.");
            shadow.Configure(shadowHost.transform, 1 << GroundLayer, new Vector2(0.86f, 0.20f));
            Assert.AreEqual(0.68f, shadow.GroundedAlpha, 1e-4f,
                "GroundedContactShadow2D.Configure default optional alpha must be 0.68f.");

            // 2. VfxRecolor.Blue on readable red texture produces CPU-remapped definition with zero ReadPixels.
            Assert.IsTrue(File.Exists(VfxRecolorSourcePath), $"Missing '{VfxRecolorSourcePath}'.");
            string recolorSource = File.ReadAllText(VfxRecolorSourcePath);
            StringAssert.DoesNotContain("ReadPixels", recolorSource, "VfxRecolor.cs must never use ReadPixels.");
            StringAssert.Contains("BlueMid", recolorSource);
            StringAssert.Contains("BlueLight", recolorSource);

            VfxRecolor.ClearCacheAndDestroy();
            var readableTex = Track(new Texture2D(4, 4, TextureFormat.RGBA32, mipChain: false, linear: false)
            {
                name = "Wave3Test_ReadableRedTex",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            });
            var pixels = new Color32[16];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color32(235, 28, 32, 255);
            readableTex.SetPixels32(pixels);
            readableTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            Assert.IsTrue(readableTex.isReadable, "Precondition: source texture must be readable.");

            Sprite sourceSprite = Track(Sprite.Create(readableTex, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 32f));
            sourceSprite.hideFlags = HideFlags.HideAndDontSave;
            VfxDefinition sourceDef = Track(VfxDefinition.Create("TestReadableBlood", new[] { sourceSprite }, 30f, 1f, 8, 1));

            VfxDefinition blueDef = VfxRecolor.Blue(sourceDef);
            Assert.IsNotNull(blueDef);
            Assert.AreNotSame(sourceDef, blueDef);
            Assert.AreSame(blueDef, VfxRecolor.Blue(sourceDef), "VfxRecolor.Blue must cache recolored definition.");
            Assert.IsNull(blueDef.MaterialOverride,
                "Readable CPU recolor path must remap sprite texture directly without attaching a shader override.");
            Assert.AreEqual(1, blueDef.Frames.Length);
            Assert.AreNotSame(sourceSprite, blueDef.Frames[0], "Readable CPU path must output a new recolored Sprite.");
            Assert.AreNotSame(readableTex, blueDef.Frames[0].texture, "Readable CPU path must output a new cobalt-cyan Texture2D.");
            Assert.AreEqual(4, blueDef.Frames[0].texture.width);
            Assert.AreEqual(4, blueDef.Frames[0].texture.height);
            Assert.AreEqual(FilterMode.Point, blueDef.Frames[0].texture.filterMode);

            // 3. PrewarmShaders.shadervariants & GraphicsSettings.asset include Universal Render Pipeline/2D/Sprite-Lit-Default.
            Shader spriteLit = Shader.Find(SpriteLitDefaultShaderName);
            Assert.IsNotNull(spriteLit, $"Shader '{SpriteLitDefaultShaderName}' must resolve via Shader.Find.");

            ShaderVariantCollection prewarmCollection = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(PrewarmShadersPath);
            Assert.IsNotNull(prewarmCollection, $"Missing '{PrewarmShadersPath}'.");
            var prewarmSo = new SerializedObject(prewarmCollection);
            SerializedProperty prewarmShaders = prewarmSo.FindProperty("m_Shaders");
            Assert.IsNotNull(prewarmShaders);
            Assert.IsTrue(prewarmShaders.isArray);

            bool foundInPrewarm = false;
            for (int i = 0; i < prewarmShaders.arraySize; i++)
            {
                SerializedProperty entry = prewarmShaders.GetArrayElementAtIndex(i);
                Shader s = entry.FindPropertyRelative("first")?.objectReferenceValue as Shader;
                if (s != null && (s == spriteLit || string.Equals(s.name, SpriteLitDefaultShaderName, StringComparison.Ordinal)))
                {
                    foundInPrewarm = true;
                    break;
                }
            }
            Assert.IsTrue(foundInPrewarm,
                $"PrewarmShaders.shadervariants must include '{SpriteLitDefaultShaderName}'.");

            UnityEngine.Object[] graphicsAssets = AssetDatabase.LoadAllAssetsAtPath(GraphicsSettingsPath);
            Assert.IsNotNull(graphicsAssets);
            Assert.Greater(graphicsAssets.Length, 0);
            var graphicsSo = new SerializedObject(graphicsAssets[0]);

            SerializedProperty alwaysIncluded = graphicsSo.FindProperty("m_AlwaysIncludedShaders");
            Assert.IsNotNull(alwaysIncluded);
            bool foundInAlwaysIncluded = false;
            for (int i = 0; i < alwaysIncluded.arraySize; i++)
            {
                Shader s = alwaysIncluded.GetArrayElementAtIndex(i).objectReferenceValue as Shader;
                if (s != null && (s == spriteLit || string.Equals(s.name, SpriteLitDefaultShaderName, StringComparison.Ordinal)))
                {
                    foundInAlwaysIncluded = true;
                    break;
                }
            }
            Assert.IsTrue(foundInAlwaysIncluded,
                $"GraphicsSettings.m_AlwaysIncludedShaders must include '{SpriteLitDefaultShaderName}'.");

            SerializedProperty preloaded = graphicsSo.FindProperty("m_PreloadedShaders");
            Assert.IsNotNull(preloaded);
            bool foundPrewarmAsset = false;
            for (int i = 0; i < preloaded.arraySize; i++)
            {
                if (preloaded.GetArrayElementAtIndex(i).objectReferenceValue == prewarmCollection)
                {
                    foundPrewarmAsset = true;
                    break;
                }
            }
            Assert.IsTrue(foundPrewarmAsset,
                "GraphicsSettings.m_PreloadedShaders must reference PrewarmShaders.shadervariants.");
        }

        // ==================== 6. Economy, Pause Reset & Wave 3 Audio ====================

        [Test]
        public void WalletAndMenuPauseReset_TrySpendGemsGuards_AndSingleSceneLoadClearsLeakedLeases()
        {
            Wallet.Reset();
            Wallet.AddGems(5);
            Assert.AreEqual(5, Wallet.Gems);

            // Negative controls: zero, negative, and over-balance spends rejected without changing balance.
            Assert.IsFalse(Wallet.TrySpendGems(0));
            Assert.IsFalse(Wallet.TrySpendGems(-3));
            Assert.IsFalse(Wallet.TrySpendGems(6));
            Assert.AreEqual(5, Wallet.Gems);

            // Positive spends.
            Assert.IsTrue(Wallet.TrySpendGems(3));
            Assert.AreEqual(2, Wallet.Gems);
            Assert.IsTrue(Wallet.TrySpendGems(2));
            Assert.AreEqual(0, Wallet.Gems);
            Assert.IsFalse(Wallet.TrySpendGems(1));

            // MenuPauseState.ResetOnSingleSceneLoad resets leaked leases, clears pause ducking, and restores timeScale.
            MenuPauseState.Acquire();
            MenuPauseState.Acquire();
            AudioSettingsService.SetPauseDucked(true);
            Time.timeScale = 0f;

            Assert.AreEqual(2, MenuPauseState.LeaseCount);
            Assert.IsTrue(MenuPauseState.IsPaused);
            Assert.IsTrue(AudioSettingsService.IsPauseDucked);

            MenuPauseState.ResetOnSingleSceneLoad();

            Assert.AreEqual(0, MenuPauseState.LeaseCount, "ResetOnSingleSceneLoad must clear leaked pause leases.");
            Assert.IsFalse(MenuPauseState.IsPaused);
            Assert.IsFalse(AudioSettingsService.IsPauseDucked, "ResetOnSingleSceneLoad must clear AudioSettingsService.IsPauseDucked.");
            Assert.AreEqual(1f, Time.timeScale, 1e-4f, "ResetOnSingleSceneLoad must restore Time.timeScale = 1f.");
        }

        [Test]
        public void Wave3AudioAssetsAndBiomeDirector_All14ResourcesLoadAt44100Hz_SfxIdExact26_AndDeathArenaExcluded()
        {
            Assert.AreEqual(26, Enum.GetValues(typeof(SfxId)).Length,
                "SfxId enum must remain exact 26 entries.");

            string[] all14ResourcePaths =
            {
                EnemyAudioFeedback.TelegraphResourcePath,
                EnemyAudioFeedback.ZombieClawResourcePath,
                EnemyAudioFeedback.ZombieLungeResourcePath,
                EnemyAudioFeedback.RatPounceResourcePath,
                EnemyAudioFeedback.ShieldDashResourcePath,
                EnemyAudioFeedback.ArcherShootResourcePath,
                EnemyAudioFeedback.GrenadierThrowResourcePath,
                EnemyAudioFeedback.EnemyDeathResourcePath,
                EnemyAudioFeedback.CritChimeResourcePath,
                EnemyAudioFeedback.RallyHealResourcePath,
                BiomeAudioDirector.MainMenuMusicResourcePath,
                BiomeAudioDirector.PrisonMusicResourcePath,
                BiomeAudioDirector.CathedralMusicResourcePath,
                BiomeAudioDirector.CathedralAmbienceResourcePath,
            };

            Assert.AreEqual(14, all14ResourcePaths.Length);
            for (int i = 0; i < all14ResourcePaths.Length; i++)
            {
                string path = all14ResourcePaths[i];
                AudioClip clip = Resources.Load<AudioClip>(path);
                Assert.IsNotNull(clip, $"Wave 3 audio resource '{path}' must load non-null via Resources.Load<AudioClip>.");
                Assert.AreEqual(44100, clip.frequency, $"Wave 3 audio resource '{path}' must be mastered at 44100 Hz.");
                Assert.Greater(clip.length, 0f, $"Wave 3 audio resource '{path}' must have positive duration.");
            }

            // Strict BossDeath / DeathArena exclusion.
            Assert.IsTrue(BiomeAudioDirector.IsDeathArenaScene("DeathArena"));
            Assert.IsNull(BiomeAudioDirector.ResolveMusicResourcePathForScene("DeathArena"),
                "DeathArena music must return null (strict BossDeath exclusion).");
            Assert.IsNull(BiomeAudioDirector.ResolveAmbienceResourcePathForScene("DeathArena"),
                "DeathArena ambience must return null (strict BossDeath exclusion).");
            Assert.AreEqual(0f, BiomeAudioDirector.ResolveMusicGainForScene("DeathArena"), 1e-4f);

            // Exact scene path mappings.
            Assert.AreEqual(BiomeAudioDirector.MainMenuMusicResourcePath,
                BiomeAudioDirector.ResolveMusicResourcePathForScene("MainMenu"));
            Assert.IsNull(BiomeAudioDirector.ResolveAmbienceResourcePathForScene("MainMenu"));

            Assert.AreEqual(BiomeAudioDirector.PrisonMusicResourcePath,
                BiomeAudioDirector.ResolveMusicResourcePathForScene("NhaGiamGiengChuong"));
            Assert.IsNull(BiomeAudioDirector.ResolveAmbienceResourcePathForScene("NhaGiamGiengChuong"));

            Assert.AreEqual(BiomeAudioDirector.CathedralMusicResourcePath,
                BiomeAudioDirector.ResolveMusicResourcePathForScene("Main_Level"));
            Assert.AreEqual(BiomeAudioDirector.CathedralAmbienceResourcePath,
                BiomeAudioDirector.ResolveAmbienceResourcePathForScene("Main_Level"));

            // Negative control: unrecognized scene returns null.
            Assert.IsNull(BiomeAudioDirector.ResolveMusicResourcePathForScene("UnknownScene"));
            Assert.IsNull(BiomeAudioDirector.ResolveAmbienceResourcePathForScene("UnknownScene"));
        }

        [Test]
        public void EnemyAudioFeedback_RoutesTelegraphAndCritThroughCombatAudioHub_AndEmitsCaptions()
        {
            var hubGo = Track(new GameObject("__Wave3EnemyAudioHub"));
            var hub = hubGo.AddComponent<CombatAudioHub>();
            InvokePrivateMethod(hub, "Awake");
            CombatAudioHub.SetUnscaledClockOverrideForTests(10.0);

            AudioSettingsService.CaptionsEnabled = true;
            MethodInfo resetFeedback = typeof(EnemyAudioFeedback).GetMethod("ResetStaticState", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(resetFeedback, "EnemyAudioFeedback must expose private static ResetStaticState.");
            resetFeedback.Invoke(null, null);
            EnemyAudioFeedback.EnsureRegistered();
            Assert.IsTrue(EnemyAudioFeedback.IsRegistered);

            var captions = new List<AudioCaptionEvent>();
            Action<AudioCaptionEvent> onCaption = evt => captions.Add(evt);
            AudioSettingsService.OnAudioCaptionEvent += onCaption;
            try
            {
                CombatFeedbackBus.EmitEnemyTelegraph("Zombie", 0, Vector3.zero);
                CombatAudioHub.SetUnscaledClockOverrideForTests(11.0);
                CombatFeedbackBus.EmitPlayerCrit(new Vector3(1f, 0f, 0f), isFatal: false);

                Assert.AreEqual(2, captions.Count,
                    "Telegraph and player crit events must emit two closed-caption events.");
                Assert.AreEqual("sfx_enemy_telegraph", captions[0].EventKey);
                Assert.AreEqual("[Địch chuẩn bị tấn công]", captions[0].DisplayText);
                Assert.AreEqual("sfx_combat_crit_chime", captions[1].EventKey);
                Assert.AreEqual("[Đòn chí mạng]", captions[1].DisplayText);

                AudioSource[] sources = hub.GetComponentsInChildren<AudioSource>(true);
                bool foundTelegraphClip = false;
                bool foundCritClip = false;
                for (int i = 0; i < sources.Length; i++)
                {
                    if (sources[i].clip == null)
                        continue;
                    if (sources[i].clip.name == "sfx_enemy_telegraph_01")
                        foundTelegraphClip = true;
                    else if (sources[i].clip.name == "sfx_combat_crit_chime_01")
                        foundCritClip = true;
                }

                Assert.IsTrue(foundTelegraphClip, "CombatAudioHub must bind sfx_enemy_telegraph_01 on EmitEnemyTelegraph.");
                Assert.IsTrue(foundCritClip, "CombatAudioHub must bind sfx_combat_crit_chime_01 on EmitPlayerCrit.");

                // Negative control: while pause-ducked, SfxGameplay events are suppressed.
                AudioSettingsService.SetPauseDucked(true);
                CombatAudioHub.SetUnscaledClockOverrideForTests(12.0);
                CombatFeedbackBus.EmitEnemyTelegraph("Zombie", 0, Vector3.zero);
                Assert.AreEqual(2, captions.Count,
                    "Gameplay SFX events must be suppressed while AudioSettingsService.IsPauseDucked is true.");
            }
            finally
            {
                AudioSettingsService.OnAudioCaptionEvent -= onCaption;
            }
        }

        [Test]
        public void PlayerRunState_FixedTickPlaysFootstepStoneWhenGroundedMoving_AndSilentWhenIdleOrAirborne()
        {
            var root = Track(new GameObject("__Wave3FootstepTest"));
            var hubGo = Track(new GameObject("__Wave3FootstepHub"));
            var hub = hubGo.AddComponent<CombatAudioHub>();
            InvokePrivateMethod(hub, "Awake");
            CombatAudioHub.SetUnscaledClockOverrideForTests(20.0);

            CreateBox(root.transform, "Floor", GroundLayer, new Vector2(0f, -0.5f), new Vector2(20f, 1f));
            PlayerHarness harness = CreatePlayerHarness(root.transform, new Vector2(0f, 0.02f));
            Physics2D.SyncTransforms();
            harness.Context.RefreshFrame();
            Assert.IsTrue(harness.Context.IsGrounded, "Precondition: player must start grounded.");

            AudioClip expectedFootstepClip = ProceduralSfxLibrary.GetClip(SfxId.FootstepStone);
            Assert.IsNotNull(expectedFootstepClip);

            AudioSource[] sources = hub.GetComponentsInChildren<AudioSource>(true);
            void ClearPoolClips()
            {
                for (int i = 0; i < sources.Length; i++)
                {
                    if (sources[i] != null && sources[i].gameObject.name.StartsWith("SFX_"))
                        sources[i].clip = null;
                }
            }
            bool HasFootstepClipBound()
            {
                for (int i = 0; i < sources.Length; i++)
                {
                    if (sources[i] != null && sources[i].gameObject.name.StartsWith("SFX_") && sources[i].clip == expectedFootstepClip)
                        return true;
                }
                return false;
            }

            harness.Machine.ForceChangeState(harness.Machine.Run);
            var runState = (PlayerRunState)harness.Machine.Current;

            // Negative control 1: idle (MoveX == 0) must not emit FootstepStone.
            ClearPoolClips();
            SetInputProperty(harness.Input, nameof(PlayerInputReader.MoveX), 0f);
            for (int i = 0; i < 15; i++)
                runState.FixedTick();
            Assert.IsFalse(HasFootstepClipBound(), "Idle grounded PlayerRunState (MoveX == 0) must not play FootstepStone.");

            // Positive control: grounded moving (MoveX == 1) emits FootstepStone after initial 0.08s cadence.
            ClearPoolClips();
            SetInputProperty(harness.Input, nameof(PlayerInputReader.MoveX), 1f);
            CombatAudioHub.SetUnscaledClockOverrideForTests(21.0);
            for (int i = 0; i < 10; i++)
                runState.FixedTick();
            Assert.IsTrue(HasFootstepClipBound(), "Grounded moving PlayerRunState must play SfxId.FootstepStone.");

            // Negative control 2: airborne player must stay silent even with MoveX == 1.
            ClearPoolClips();
            harness.PlayerGo.transform.position = new Vector3(0f, 6f, 0f);
            harness.PlayerGo.GetComponent<Rigidbody2D>().position = new Vector2(0f, 6f);
            Physics2D.SyncTransforms();
            harness.Context.RefreshFrame();
            Assert.IsFalse(harness.Context.IsGrounded, "Precondition: elevated player must be airborne.");
            CombatAudioHub.SetUnscaledClockOverrideForTests(22.0);
            for (int i = 0; i < 20; i++)
                runState.FixedTick();
            Assert.IsFalse(HasFootstepClipBound(), "Airborne PlayerRunState must not play FootstepStone.");
        }

        [Test]
        public void EnemyAudioFeedback_RoutesAll5AttackKindsDeathAndRally_AndIgnoresZeroHeal()
        {
            var hubGo = Track(new GameObject("__Wave3AllEnemyAudioHub"));
            var hub = hubGo.AddComponent<CombatAudioHub>();
            InvokePrivateMethod(hub, "Awake");
            AudioSettingsService.CaptionsEnabled = true;

            EnemyAudioFeedback.EnsureRegistered();
            // Verify idempotency: second EnsureRegistered does not double-subscribe.
            EnemyAudioFeedback.EnsureRegistered();

            var captions = new List<AudioCaptionEvent>();
            Action<AudioCaptionEvent> onCaption = evt => captions.Add(evt);
            AudioSettingsService.OnAudioCaptionEvent += onCaption;
            try
            {
                (string enemyId, int attackKind, string expectedKey, string expectedClip)[] cases =
                {
                    ("Zombie", 0, "sfx_enemy_zombie_claw", "sfx_enemy_zombie_claw_01"),
                    ("Zombie", 1, "sfx_enemy_zombie_lunge", "sfx_enemy_zombie_lunge_01"),
                    ("Rat", 1, "sfx_enemy_rat_pounce", "sfx_enemy_rat_pounce_01"),
                    ("Shield", 2, "sfx_enemy_shield_dash", "sfx_enemy_shield_dash_01"),
                    ("Archer", 3, "sfx_enemy_archer_shoot", "sfx_enemy_archer_shoot_01"),
                    ("Grenadier", 4, "sfx_enemy_grenadier_throw", "sfx_enemy_grenadier_throw_01"),
                };

                AudioSource[] sources = hub.GetComponentsInChildren<AudioSource>(true);
                double clock = 30.0;
                for (int i = 0; i < cases.Length; i++)
                {
                    clock += 0.5;
                    CombatAudioHub.SetUnscaledClockOverrideForTests(clock);
                    int before = captions.Count;
                    CombatFeedbackBus.EmitEnemyAttack(cases[i].enemyId, cases[i].attackKind, Vector3.zero);
                    Assert.AreEqual(before + 1, captions.Count,
                        $"EmitEnemyAttack({cases[i].enemyId}, {cases[i].attackKind}) must emit exactly one caption (no double registration).");
                    Assert.AreEqual(cases[i].expectedKey, captions[captions.Count - 1].EventKey);

                    bool foundClip = false;
                    for (int s = 0; s < sources.Length; s++)
                    {
                        if (sources[s] != null && sources[s].clip != null && sources[s].clip.name == cases[i].expectedClip)
                        {
                            foundClip = true;
                            break;
                        }
                    }
                    Assert.IsTrue(foundClip, $"Expected CombatAudioHub to bind '{cases[i].expectedClip}'.");
                }

                // Enemy defeat & Rally heal positive paths.
                clock += 0.5;
                CombatAudioHub.SetUnscaledClockOverrideForTests(clock);
                CombatFeedbackBus.EmitEnemyDefeated("Rat", Vector3.zero);
                Assert.AreEqual("sfx_enemy_death", captions[captions.Count - 1].EventKey);

                clock += 0.5;
                CombatAudioHub.SetUnscaledClockOverrideForTests(clock);
                CombatFeedbackBus.EmitPlayerRallyHealed(Vector3.zero, 12);
                Assert.AreEqual("sfx_combat_rally_heal", captions[captions.Count - 1].EventKey);

                // Negative control: zero/negative rally heal emits nothing.
                int countBeforeZero = captions.Count;
                clock += 0.5;
                CombatAudioHub.SetUnscaledClockOverrideForTests(clock);
                CombatFeedbackBus.EmitPlayerRallyHealed(Vector3.zero, 0);
                Assert.AreEqual(countBeforeZero, captions.Count, "Zero rally heal must not emit audio or caption.");
            }
            finally
            {
                AudioSettingsService.OnAudioCaptionEvent -= onCaption;
            }
        }

        [Test]
        public void BiomeAudioDirector_DucksInVaultA_SuppressesAndRestoresProceduralAmbientOnDestroy_AndDeathArenaNoOp()
        {
            var hubGo = Track(new GameObject("__Wave3BiomeHub"));
            var hub = hubGo.AddComponent<CombatAudioHub>();
            InvokePrivateMethod(hub, "Awake");
            CombatAudioHub.SetProceduralAmbientEnabled(true);
            CombatAudioHub.SetAmbientMultiplier(1.0f);

            var directorGo = Track(new GameObject("__Wave3BiomeDirector"));
            var director = directorGo.AddComponent<BiomeAudioDirector>();
            InvokePrivateMethod(director, "Awake");

            // Stage 1 normal exploration: music target = PrisonMusicGain, not sanctuary ducked.
            InvokePrivateMethod(director, "ApplySceneAudio", "NhaGiamGiengChuong");
            Assert.IsFalse(GetPrivateField<bool>(director, "_sanctuaryDucked"));
            Assert.AreEqual(BiomeAudioDirector.PrisonMusicGain, GetPrivateField<float>(director, "_musicTargetGain"), 1e-4f);

            // Stage 1 VaultA sanctuary active (AmbientMultiplier < 0.05): ducks music cleanly to 0.
            CombatAudioHub.SetAmbientMultiplier(0.0f);
            InvokePrivateMethod(director, "ApplySceneAudio", "NhaGiamGiengChuong");
            Assert.IsTrue(GetPrivateField<bool>(director, "_sanctuaryDucked"),
                "VaultA sanctuary (AmbientMultiplier == 0) must set _sanctuaryDucked = true.");
            Assert.AreEqual(0f, GetPrivateField<float>(director, "_musicTargetGain"), 1e-4f,
                "VaultA sanctuary must fade Stage 1 BGM target to 0.");

            // Leaving VaultA restores Stage 1 music target.
            CombatAudioHub.SetAmbientMultiplier(1.0f);
            InvokePrivateMethod(director, "ApplySceneAudio", "NhaGiamGiengChuong");
            Assert.IsFalse(GetPrivateField<bool>(director, "_sanctuaryDucked"));
            Assert.AreEqual(BiomeAudioDirector.PrisonMusicGain, GetPrivateField<float>(director, "_musicTargetGain"), 1e-4f);

            // Stage 2 (Main_Level) suppresses procedural dungeon ambient bed cleanly.
            InvokePrivateMethod(director, "ApplySceneAudio", "Main_Level");
            Assert.IsFalse(CombatAudioHub.IsProceduralAmbientEnabled,
                "Main_Level cathedral ambience must suppress CombatAudioHub procedural ambient.");
            Assert.IsTrue(GetPrivateField<bool>(director, "_suppressedProceduralAmbient"));

            // Negative control: DeathArena stops director playback without flipping procedural ambient flag.
            InvokePrivateMethod(director, "ApplySceneAudio", "DeathArena");
            Assert.IsNull(director.MusicSource.clip);
            Assert.IsNull(director.AmbienceSource.clip);
            Assert.IsFalse(CombatAudioHub.IsProceduralAmbientEnabled,
                "DeathArena no-op must not touch CombatAudioHub.SetProceduralAmbientEnabled.");

            // Re-enter Main_Level then invoke OnDestroy (EditMode DestroyImmediate skips MonoBehaviour.OnDestroy)
            // -> OnDestroy must restore procedural ambient cleanly.
            InvokePrivateMethod(director, "ApplySceneAudio", "Main_Level");
            Assert.IsFalse(CombatAudioHub.IsProceduralAmbientEnabled);
            InvokePrivateMethod(director, "OnDestroy");
            UnityEngine.Object.DestroyImmediate(directorGo);
            Assert.IsTrue(CombatAudioHub.IsProceduralAmbientEnabled,
                "BiomeAudioDirector.OnDestroy must restore CombatAudioHub procedural ambient when suppressed.");
        }

        [Test]
        public void DarkFantasyHud_AudioCaptionToast_HiddenByDefault_ShowsDirectionalCaptionWhenEnabled_AndHidesOnDisable()
        {
            var canvasGo = Track(new GameObject("__Wave3CaptionCanvas", typeof(RectTransform), typeof(Canvas)));
            var healthRoot = new GameObject("HealthBar", typeof(RectTransform));
            healthRoot.transform.SetParent(canvasGo.transform, false);
            var trackGo = new GameObject("Track", typeof(RectTransform), typeof(Image));
            trackGo.transform.SetParent(healthRoot.transform, false);
            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(trackGo.transform, false);
            var healthView = healthRoot.AddComponent<HealthBarView>();
            SetPrivateField(healthView, "_fill", fillGo.GetComponent<RectTransform>());

            var hudGo = Track(new GameObject("__Wave3CaptionHud"));
            var hud = hudGo.AddComponent<DarkFantasyHud>();
            InvokePrivateMethod(hud, "Awake");
            InvokePrivateMethod(hud, "Start");

            Assert.IsNotNull(hud.AudioCaptionToastRoot, "DarkFantasyHud must build AudioCaptionToast on Start.");
            Assert.IsNotNull(hud.AudioCaptionToastText);

            // Negative control: default CaptionsEnabled == false keeps toast hidden even when caption events fire.
            AudioSettingsService.CaptionsEnabled = false;
            Assert.IsFalse(hud.AudioCaptionToastRoot.activeSelf, "AudioCaptionToast must be hidden by default.");
            AudioSettingsService.EmitCaption("sfx_enemy_telegraph", "[Địch chuẩn bị tấn công]", AudioBus.SfxGameplay, AudioPriority.Critical, -0.5f);
            Assert.IsFalse(hud.AudioCaptionToastRoot.activeSelf, "Toast must stay hidden while CaptionsEnabled is false.");

            // Positive: enabling CaptionsEnabled displays directional cues with zero raycast blocking.
            AudioSettingsService.CaptionsEnabled = true;
            AudioSettingsService.EmitCaption("sfx_enemy_telegraph", "[Địch chuẩn bị tấn công]", AudioBus.SfxGameplay, AudioPriority.Critical, -0.5f);
            Assert.IsTrue(hud.AudioCaptionToastRoot.activeSelf, "Toast must appear when CaptionsEnabled is true.");
            Assert.AreEqual("← [Địch chuẩn bị tấn công]", hud.AudioCaptionToastText.text);
            foreach (Graphic g in hud.AudioCaptionToastRoot.GetComponentsInChildren<Graphic>(true))
                Assert.IsFalse(g.raycastTarget, $"Caption toast graphic '{g.name}' must never block raycasts.");

            AudioSettingsService.EmitCaption("sfx_combat_crit_chime", "[Đòn chí mạng]", AudioBus.SfxGameplay, AudioPriority.High, 0.6f);
            Assert.AreEqual("[Đòn chí mạng] →", hud.AudioCaptionToastText.text);

            // Toggling captions off hides toast immediately; OnDestroy cleanly unsubscribes.
            AudioSettingsService.CaptionsEnabled = false;
            Assert.IsFalse(hud.AudioCaptionToastRoot.activeSelf, "Disabling CaptionsEnabled must immediately hide the toast.");
            InvokePrivateMethod(hud, "OnDestroy");
            UnityEngine.Object.DestroyImmediate(hudGo);
            AudioSettingsService.CaptionsEnabled = true;
            Assert.DoesNotThrow(() => AudioSettingsService.EmitCaption("sfx_enemy_death", "[Hạ gục kẻ địch]", AudioBus.SfxGameplay, AudioPriority.High, 0f));
        }

        // ==================== Helpers ====================

        private readonly struct PlayerHarness
        {
            public readonly GameObject PlayerGo;
            public readonly PlayerController Controller;
            public readonly PlayerContext Context;
            public readonly PlayerStateMachine Machine;
            public readonly PlayerInputReader Input;
            public readonly PlayerBow Bow;

            public PlayerHarness(
                GameObject playerGo,
                PlayerController controller,
                PlayerContext context,
                PlayerStateMachine machine,
                PlayerInputReader input,
                PlayerBow bow)
            {
                PlayerGo = playerGo;
                Controller = controller;
                Context = context;
                Machine = machine;
                Input = input;
                Bow = bow;
            }
        }

        private PlayerHarness CreatePlayerHarness(Transform parent, Vector2 position)
        {
            var config = AssetDatabase.LoadAssetAtPath<PlayerMovementConfig>(PlayerConfigPath);
            var swordData = AssetDatabase.LoadAssetAtPath<WeaponData>(StartSwordPath);
            var bowData = AssetDatabase.LoadAssetAtPath<BowWeaponData>(StartBowPath);
            var arrowPrefab = AssetDatabase.LoadAssetAtPath<RecoverableArrow>(PlayerArrowPrefabPath);
            var animController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(PlayerControllerPath);

            Assert.IsNotNull(config);
            Assert.IsNotNull(swordData);
            Assert.IsNotNull(bowData);
            Assert.IsNotNull(arrowPrefab);
            Assert.IsNotNull(animController);

            var playerGo = new GameObject("PlayerHarness");
            playerGo.transform.SetParent(parent);
            playerGo.layer = PlayerLayer;
            playerGo.transform.position = position;

            var rb = playerGo.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.gravityScale = config.GravityScale;
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;
            rb.position = position;

            var col = playerGo.AddComponent<BoxCollider2D>();
            col.size = new Vector2(0.8f, 1.6f);
            col.offset = new Vector2(0f, 0.8f);

            var visualGo = new GameObject("Visual");
            visualGo.transform.SetParent(playerGo.transform, false);
            var sr = visualGo.AddComponent<SpriteRenderer>();
            var animator = visualGo.AddComponent<Animator>();
            animator.runtimeAnimatorController = animController;
            animator.Rebind();
            animator.Update(0f);

            var animBridge = playerGo.AddComponent<PlayerAnimatorBridge>();
            SetPrivateField(animBridge, "_animator", animator);
            InvokePrivateMethod(animBridge, "Awake");

            var input = playerGo.AddComponent<PlayerInputReader>();
            var health = playerGo.AddComponent<Health>();
            health.RestoreFull();

            var bow = playerGo.AddComponent<PlayerBow>();
            SetPrivateField(bow, "_data", bowData);
            SetPrivateField(bow, "_arrowPrefab", arrowPrefab);

            var controller = playerGo.AddComponent<PlayerController>();
            SetPrivateField(controller, "_config", config);
            SetPrivateField(controller, "_input", input);
            SetPrivateField(controller, "_animator", animBridge);
            SetPrivateField(controller, "_sprite", sr);
            SetPrivateField(controller, "_groundMask", (LayerMask)((1 << GroundLayer) | (1 << OneWayLayer)));
            SetPrivateField(controller, "_rollPassThroughMask", (LayerMask)(1 << EnemyLayer));
            SetPrivateField(controller, "_climbableMask", (LayerMask)(1 << ClimbableLayer));
            SetPrivateField(controller, "_health", health);
            SetPrivateField(controller, "_weapon", swordData);
            SetPrivateField(controller, "_bow", bow);
            SetPrivateField(controller, "_attackTargets", (LayerMask)(1 << EnemyLayer));
            SetPrivateField(controller, "_autoRespawn", false);

            InvokePrivateMethod(controller, "Awake");
            var machine = GetPrivateField<PlayerStateMachine>(controller, "_machine");
            return new PlayerHarness(playerGo, controller, controller.Context, machine, input, bow);
        }

        private EnemyContext CreateEnemyContextHarness(
            Transform parent,
            Vector2 position,
            LayerMask groundMask,
            LayerMask targetMask,
            int maxHealth,
            EnemyData.Skill[] skills = null)
        {
            var data = Track(ScriptableObject.CreateInstance<EnemyData>());
            SetPrivateField(data, "_maxHealth", maxHealth);
            SetPrivateField(data, "_skills", skills ?? Array.Empty<EnemyData.Skill>());
            return CreateEnemyContextHarnessWithData(parent, position, groundMask, targetMask, data);
        }

        private static EnemyContext CreateEnemyContextHarnessWithData(
            Transform parent,
            Vector2 position,
            LayerMask groundMask,
            LayerMask targetMask,
            EnemyData data)
        {
            var enemyGo = new GameObject("EnemyHarness");
            enemyGo.transform.SetParent(parent);
            enemyGo.layer = EnemyLayer;
            enemyGo.transform.position = position;

            var rb = enemyGo.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.gravityScale = 0f;
            rb.position = position;

            var col = enemyGo.AddComponent<BoxCollider2D>();
            col.size = new Vector2(0.8f, 1.5f);
            col.offset = new Vector2(0f, 0.75f);

            var sr = enemyGo.AddComponent<SpriteRenderer>();
            var animator = enemyGo.AddComponent<Animator>();
            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ZombieControllerPath);
            if (controller != null)
            {
                animator.runtimeAnimatorController = controller;
                animator.Rebind();
                animator.Update(0f);
            }

            var enemyAnim = enemyGo.AddComponent<EnemyAnimator>();
            SetPrivateField(enemyAnim, "_animator", animator);
            SetPrivateField(enemyAnim, "_renderer", sr);
            InvokePrivateMethod(enemyAnim, "Awake");

            var health = enemyGo.AddComponent<Health>();
            health.Initialize(data.MaxHealth, 0f);

            return new EnemyContext(rb, col, enemyAnim, health, data, groundMask, targetMask);
        }

        private static Health CreateEnemyTarget(Transform parent, string name, Vector2 position, int maxHp)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent);
            go.layer = EnemyLayer;
            go.transform.position = position;

            var health = go.AddComponent<Health>();
            health.Initialize(maxHp, 0f);

            var col = go.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = new Vector2(0.8f, 1.5f);
            col.offset = new Vector2(0f, 0.75f);

            var hurtbox = go.AddComponent<Hurtbox>();
            SetPrivateField(hurtbox, "_health", health);
            return health;
        }

        private static GameObject CreateBox(Transform parent, string name, int layer, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent);
            go.layer = layer;
            go.transform.position = position;
            var col = go.AddComponent<BoxCollider2D>();
            col.size = size;
            return go;
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            _created.Add(obj);
            return obj;
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Missing private field {target.GetType().Name}.{fieldName}");
            field.SetValue(target, value);
        }

        private static T GetPrivateField<T>(object target, string fieldName)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Missing private field {target.GetType().Name}.{fieldName}");
            return (T)field.GetValue(target);
        }

        private static void InvokePrivateMethod(object target, string methodName, params object[] args)
        {
            MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(method, $"Missing private method {target.GetType().Name}.{methodName}");
            method.Invoke(target, args);
        }

        private static void SetInputProperty(PlayerInputReader input, string propertyName, object value)
        {
            PropertyInfo prop = typeof(PlayerInputReader).GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public);
            Assert.IsNotNull(prop, $"Missing property PlayerInputReader.{propertyName}");
            prop.SetValue(input, value);
        }
    }
}
