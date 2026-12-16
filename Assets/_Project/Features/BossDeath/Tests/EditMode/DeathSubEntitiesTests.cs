using System.Collections.Generic;
using System.Reflection;
using DeadCells.Combat;
using NUnit.Framework;
using UnityEngine;

namespace DeadCells.BossDeath.Tests
{
    public sealed class DeathSubEntitiesTests
    {
        private const int TargetTestLayer = 30;
        private const int WallTestLayer = 31;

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
            Physics2D.SyncTransforms();
        }

        [Test]
        public void DeathScytheEntity_FliesAt27UnitsPerSec_Uses7Point5By3Point0Hitbox_Enforces1SecondDtCooldown_AndFiresOnHit()
        {
            GameObject targetGo = CreateTargetWithHealth(new Vector2(27f, 0f), maxHp: 100, out Health targetHealth);
            LayerMask targetMask = 1 << TargetTestLayer;

            // Place a solid wall directly in the scythe path to prove walls are ignored
            CreateWallCollider(new Vector2(10f, 0f), new Vector2(1f, 8f));
            Physics2D.SyncTransforms();

            var scytheGo = Track(new GameObject("DeathScythe_Test"));
            var scythe = scytheGo.AddComponent<DeathScytheEntity>();
            scythe.AutoTickInUnityLifecycle = false;

            int hitCallbackCount = 0;
            int lastDamage = 0;
            scythe.Initialize(
                startPos: Vector2.zero,
                targetPos: new Vector2(27f, 0f),
                speedUnitsPerSec: DeathScytheEntity.DefaultSpeedUnitsPerSec,
                damage: 20,
                targetMask: targetMask,
                onHit: (health, info) =>
                {
                    hitCallbackCount++;
                    lastDamage = info.Amount;
                });

            Assert.AreEqual(27.0f, scythe.SpeedUnitsPerSec, 1e-4f);
            Assert.AreEqual(7.5f, scythe.HitboxWidthUnits, 1e-4f);
            Assert.AreEqual(3.0f, scythe.HitboxHeightUnits, 1e-4f);

            // Step 0.5s -> should travel exactly 13.5u (27 u/s * 0.5s), passing straight through wall at x=10
            for (int i = 0; i < 10; i++)
            {
                scythe.Tick(0.05f);
            }

            Assert.AreEqual(13.5f, scythe.Position.x, 1e-3f);
            Assert.IsFalse(scythe.HasReachedTarget);
            Assert.AreEqual(0, hitCallbackCount, "Target at x=27 must not be hit while scythe is at x=13.5.");

            // Step another 0.5s -> reaches x=27 and hits target; track elapsed time since first hit
            float elapsedSinceFirstHit = 0f;
            for (int i = 0; i < 10; i++)
            {
                bool hadHitBefore = hitCallbackCount > 0;
                scythe.Tick(0.05f);
                if (hadHitBefore)
                {
                    elapsedSinceFirstHit += 0.05f;
                }
            }

            Assert.IsTrue(scythe.HasReachedTarget);
            Assert.AreEqual(27f, scythe.Position.x, 1e-3f);
            Assert.AreEqual(1, hitCallbackCount);
            Assert.AreEqual(20, lastDamage);
            Assert.AreEqual(80, targetHealth.Current);
            Assert.IsTrue(scythe.IsTargetOnCooldown(targetHealth));

            // Negative control: step up to 0.90s since first hit (< 1.0s cooldown) -> must NOT hit a second time
            while (elapsedSinceFirstHit + 0.05f <= 0.90f + 1e-4f)
            {
                scythe.Tick(0.05f);
                elapsedSinceFirstHit += 0.05f;
            }

            Assert.AreEqual(1, hitCallbackCount, "Per-target 1.0s dt cooldown must block repeat hits before 1.0s.");
            Assert.AreEqual(80, targetHealth.Current);

            // Step past 1.0s total since first hit -> cooldown expires and hits a second time
            for (int i = 0; i < 4; i++)
            {
                scythe.Tick(0.05f);
            }

            Assert.AreEqual(2, hitCallbackCount, "Target must be hit again once 1.0s dt cooldown expires.");
            Assert.AreEqual(60, targetHealth.Current);

            // Negative control: move target outside 7.5 x 3.0 hitbox (half-height 1.5 + target half-height 0.25 -> y=2.5 is clear)
            targetGo.transform.position = new Vector3(27f, 3.0f, 0f);
            Physics2D.SyncTransforms();
            for (int i = 0; i < 25; i++)
            {
                scythe.Tick(0.05f);
            }

            Assert.AreEqual(2, hitCallbackCount, "Target outside 7.5u x 3.0u hitbox must not take damage.");
        }

        [Test]
        public void DeathSickleEntity_IsHarmlessDuring1SecondFadeIn_OvershootsBy2Point5To3Point5Cells_AndDiesInOneHitAfterFadeIn()
        {
            GameObject targetGo = CreateTargetWithHealth(Vector2.zero, maxHp: 100, out Health targetHealth);
            LayerMask targetMask = 1 << TargetTestLayer;
            Physics2D.SyncTransforms();

            var sickleGo = Track(new GameObject("DeathSickle_Test"));
            var sickleHurtbox = sickleGo.AddComponent<CircleCollider2D>();
            sickleHurtbox.radius = DeathSickleEntity.DefaultRadiusUnits;
            var sickle = sickleGo.AddComponent<DeathSickleEntity>();
            sickle.AutoTickInUnityLifecycle = false;
            sickle.DestroyGameObjectOnDeath = false;
            sickle.RandomRange = (min, max) => (min + max) * 0.5f; // Deterministic midpoint: delay 1.2s, overshoot 2.25u (3.0 cells)

            int destroyedCallbacks = 0;
            sickle.Initialize(
                spawnPos: Vector2.zero,
                target: targetGo.transform,
                speedUnitsPerSec: DeathSickleEntity.DefaultSpeedUnitsPerSec,
                damage: 14,
                targetMask: targetMask,
                onDestroyed: _ => destroyedCallbacks++);

            Assert.AreEqual(0.6f, sickle.RadiusUnits, 1e-4f);
            Assert.IsTrue(sickle.IsFadingIn);

            // Negative control during 1.0s fade-in: overlapping target takes ZERO damage AND sickle ignores incoming attacks
            for (int i = 0; i < 9; i++)
            {
                sickle.Tick(0.1f); // 0.9s elapsed
                bool hurtDuringFade = sickle.Health.TakeDamage(new DamageInfo(50, 1, 0f, 0f, false, targetGo));
                Assert.IsFalse(hurtDuringFade, "Sickle must be invulnerable/untargetable during 1.0s fade-in.");
            }

            Assert.IsTrue(sickle.IsFadingIn);
            Assert.AreEqual(100, targetHealth.Current, "Sickle must be harmless during 1.0s fade-in.");
            Assert.IsFalse(sickle.IsDead);

            // Move target to x=4.0 before fade-in completes, then finish fade-in + first dash wait (1.2s)
            targetGo.transform.position = new Vector3(4.0f, 0f, 0f);
            Physics2D.SyncTransforms();

            sickle.Tick(0.1f); // completes 1.0s fade-in
            Assert.IsFalse(sickle.IsFadingIn);

            // Advance 1.30s (26 x 0.05s) so 1.2s delay expires and at least one dash integration tick runs
            for (int i = 0; i < 26; i++)
            {
                sickle.Tick(0.05f);
            }

            Assert.IsTrue(sickle.IsDashing, "Sickle should start dashing after first dash delay.");
            Assert.That(sickle.LastOvershootUnits, Is.InRange(DeathSickleEntity.MinOvershootUnits, DeathSickleEntity.MaxOvershootUnits));
            Assert.AreEqual(2.25f, sickle.LastOvershootUnits, 1e-4f);
            Assert.AreEqual(6.25f, sickle.DashTarget.x, 1e-3f, "Dash target must overshoot target (4.0) by 2.25u (3 cells).");
            Assert.AreEqual(4.5f, sickle.Velocity.magnitude, 1e-3f, "Sickle linear dash speed must be 4.5 u/s.");

            // Continue dashing through target at x=4.0 -> target takes 14 damage once (1.0s cooldown enforced)
            for (int i = 0; i < 35; i++)
            {
                sickle.Tick(0.05f);
            }

            Assert.AreEqual(86, targetHealth.Current, "Sickle should damage target once while passing through.");

            // After fade-in, a single 1-damage hit kills the sickle
            bool killed = sickle.Health.TakeDamage(new DamageInfo(1, 1, 0f, 0f, false, targetGo));
            Assert.IsTrue(killed);
            Assert.IsTrue(sickle.IsDead);
            Assert.AreEqual(1, destroyedCallbacks);
        }

        [Test]
        public void DeathChainEntity_ScalesSpeed15Point75To33Point75_AndTriggersGrabOnceWithin0Point75Units()
        {
            // Verify exact distance-scaled speed curve: Clamp(dist / 7.5, 0.7, 1.5) * 22.5 = 15.75..33.75 u/s
            Assert.AreEqual(15.75f, DeathChainEntity.ComputeScaledSpeedUnitsPerSec(1.0f), 1e-4f);
            Assert.AreEqual(15.75f, DeathChainEntity.ComputeScaledSpeedUnitsPerSec(5.25f), 1e-4f);
            Assert.AreEqual(22.50f, DeathChainEntity.ComputeScaledSpeedUnitsPerSec(7.5f), 1e-4f);
            Assert.AreEqual(33.75f, DeathChainEntity.ComputeScaledSpeedUnitsPerSec(11.25f), 1e-4f);
            Assert.AreEqual(33.75f, DeathChainEntity.ComputeScaledSpeedUnitsPerSec(30.0f), 1e-4f);

            GameObject targetGo = CreateTargetWithHealth(new Vector2(7.5f, 0f), maxHp: 100, out _);

            var chainGo = Track(new GameObject("DeathChain_Test"));
            var chain = chainGo.AddComponent<DeathChainEntity>();
            chain.AutoTickInUnityLifecycle = false;

            int grabCount = 0;
            Vector2 grabbedAt = Vector2.zero;
            chain.Initialize(
                originPos: Vector2.zero,
                target: targetGo.transform,
                grabRadius: DeathChainEntity.DefaultGrabRadiusUnits,
                onTargetGrabbed: (entity, pos) =>
                {
                    grabCount++;
                    grabbedAt = pos;
                });

            Assert.AreEqual(22.5f, chain.SpeedUnitsPerSec, 1e-4f);
            Assert.AreEqual(0.75f, chain.GrabRadiusUnits, 1e-4f);
            Assert.IsFalse(chain.HasGrabbed);

            // Step 0.25s -> tip travels 5.625u, still 1.875u away (> 0.75u grab radius)
            chain.Tick(0.25f);
            Assert.AreEqual(5.625f, chain.TipPosition.x, 1e-3f);
            Assert.IsFalse(chain.HasGrabbed);
            Assert.AreEqual(0, grabCount);

            // Step 0.06s -> travels 1.35u, remaining distance 0.525u <= 0.75u -> grabs!
            chain.Tick(0.06f);
            Assert.IsTrue(chain.HasGrabbed);
            Assert.AreEqual(1, grabCount);
            Assert.AreEqual(7.5f, grabbedAt.x, 1e-3f);

            // Tick repeatedly after grab -> must NEVER fire callback a second time, and tip tracks target
            targetGo.transform.position = new Vector3(8.5f, 1.0f, 0f);
            chain.Tick(0.1f);
            chain.Tick(0.1f);
            Assert.AreEqual(1, grabCount, "onTargetGrabbed must fire strictly once.");
            Assert.AreEqual(8.5f, chain.TipPosition.x, 1e-3f);
            Assert.AreEqual(1.0f, chain.TipPosition.y, 1e-3f);

            // Negative control: self-cleans without grabbing if target dies mid-flight
            GameObject deadTargetGo = CreateTargetWithHealth(new Vector2(20f, 0f), maxHp: 10, out Health deadTargetHealth);
            var secondChainGo = Track(new GameObject("DeathChain_DeadTarget_Test"));
            var secondChain = secondChainGo.AddComponent<DeathChainEntity>();
            secondChain.AutoTickInUnityLifecycle = false;

            int secondGrabCount = 0;
            secondChain.Initialize(Vector2.zero, deadTargetGo.transform, 0.75f, (_, _) => secondGrabCount++);
            deadTargetHealth.TakeDamage(new DamageInfo(50, 1, 0f, 0f, false, secondChainGo));
            secondChain.Tick(0.05f);

            Assert.IsTrue(secondChain.IsDisposed, "Chain must self-clean when target dies before grab.");
            Assert.AreEqual(0, secondGrabCount);
        }

        [Test]
        public void HomingSoulProjectile_Uses30Hz0Point95Drag_0Point225Radius_ClampsTurnTo120Deg_AndExpiresAtLifetime()
        {
            // Part 1: Verify exact 30 Hz drag Pow(0.95, dt * 30) with no target + lifetime expiry
            var dragGo = Track(new GameObject("HomingSoul_Drag_Test"));
            var dragProj = dragGo.AddComponent<HomingSoulProjectile>();
            dragProj.AutoTickInUnityLifecycle = false;
            dragProj.DestroyGameObjectOnFinish = false;

            int finishedCount = 0;
            dragProj.Initialize(
                originPos: Vector2.zero,
                initialAngleRad: 0f,
                initialSpeedUnitsPerSec: HomingSoulProjectile.DefaultInitialSpeedUnitsPerSec,
                lifetime: HomingSoulProjectile.DefaultLifetimeSeconds,
                damage: 16,
                target: null,
                targetMask: 1 << TargetTestLayer,
                onExpiredOrHit: _ => finishedCount++);

            Assert.AreEqual(0.225f, dragProj.RadiusUnits, 1e-5f);
            Assert.AreEqual(9.0f, dragProj.Velocity.magnitude, 1e-4f);

            // Step 1/30s -> exact single 30 Hz tick drag of 0.95
            const float tick30Hz = 1f / 30f;
            dragProj.Tick(tick30Hz);
            Assert.AreEqual(9.0f * 0.95f, dragProj.Velocity.magnitude, 1e-4f);

            // Step to 1.90s -> still alive
            for (int i = 0; i < 56; i++)
            {
                dragProj.Tick(tick30Hz);
            }

            Assert.IsFalse(dragProj.IsExpired);
            Assert.AreEqual(0, finishedCount);

            // Step past 2.0s lifetime -> expires once
            for (int i = 0; i < 5; i++)
            {
                dragProj.Tick(tick30Hz);
            }

            Assert.IsTrue(dragProj.IsExpired);
            Assert.IsFalse(dragProj.HasHitTarget);
            Assert.AreEqual(1, finishedCount);

            // Part 2: Verify +/-120 deg max turn clamp relative to initialAngleRad when target is directly behind (180 deg)
            var rearTargetGo = Track(new GameObject("RearTarget"));
            rearTargetGo.transform.position = new Vector3(-20f, 0.01f, 0f);

            var turnGo = Track(new GameObject("HomingSoul_TurnClamp_Test"));
            var turnProj = turnGo.AddComponent<HomingSoulProjectile>();
            turnProj.AutoTickInUnityLifecycle = false;
            turnProj.DestroyGameObjectOnFinish = false;

            turnProj.Initialize(
                originPos: Vector2.zero,
                initialAngleRad: 0f,
                initialSpeedUnitsPerSec: HomingSoulProjectile.DefaultInitialSpeedUnitsPerSec,
                lifetime: 2.0f,
                damage: 16,
                target: rearTargetGo.transform,
                targetMask: 1 << TargetTestLayer);

            float maxAllowedRad = HomingSoulProjectile.MaxTurnAngleDeg * Mathf.Deg2Rad;
            for (int i = 0; i < 50; i++)
            {
                turnProj.Tick(tick30Hz);
                float heading = Mathf.Atan2(turnProj.Velocity.y, turnProj.Velocity.x);
                float deltaFromInitial = Mathf.Abs(HomingSoulProjectile.NormalizeAngleRad(heading - turnProj.InitialAngleRad));
                Assert.LessOrEqual(deltaFromInitial, maxAllowedRad + 1e-3f,
                    $"Heading delta {deltaFromInitial * Mathf.Rad2Deg:F2} deg exceeded +/-120 deg clamp at step {i}.");
            }

            // Part 3: Verify ignores walls and damages target on overlap within 0.225u radius
            CreateWallCollider(new Vector2(2.0f, 0f), new Vector2(0.5f, 6f));
            GameObject frontTargetGo = CreateTargetWithHealth(new Vector2(4.0f, 0f), maxHp: 100, out Health frontHealth);
            Physics2D.SyncTransforms();

            var hitGo = Track(new GameObject("HomingSoul_Hit_Test"));
            var hitProj = hitGo.AddComponent<HomingSoulProjectile>();
            hitProj.AutoTickInUnityLifecycle = false;
            hitProj.DestroyGameObjectOnFinish = false;

            int hitCallbacks = 0;
            hitProj.Initialize(
                originPos: Vector2.zero,
                initialAngleRad: 0f,
                initialSpeedUnitsPerSec: HomingSoulProjectile.DefaultInitialSpeedUnitsPerSec,
                lifetime: 2.0f,
                damage: 16,
                target: frontTargetGo.transform,
                targetMask: 1 << TargetTestLayer,
                onExpiredOrHit: _ => hitCallbacks++);

            for (int i = 0; i < 60 && !hitProj.HasHitTarget && !hitProj.IsExpired; i++)
            {
                hitProj.Tick(0.02f);
            }

            Assert.IsTrue(hitProj.HasHitTarget, "HomingSoulProjectile must fly through walls and hit target.");
            Assert.IsFalse(hitProj.IsExpired);
            Assert.AreEqual(1, hitCallbacks);
            Assert.AreEqual(84, frontHealth.Current);
        }

        [Test]
        public void SoulOrbEntity_EasesOver1Point5sTo2Point25OrbitAt3RadPerSec_AndSpiralsAt12RadPerSecToChestAnchor()
        {
            var bossCenterGo = Track(new GameObject("BossCenter"));
            bossCenterGo.transform.position = new Vector3(10f, 4f, 0f);

            var chestAnchorGo = Track(new GameObject("Bip001_Spine2"));
            chestAnchorGo.transform.position = new Vector3(11.5f, 5.25f, 0f);

            var orbGo = Track(new GameObject("SoulOrb_Test"));
            var orb = orbGo.AddComponent<SoulOrbEntity>();
            orb.AutoTickInUnityLifecycle = false;

            Vector2 heroHead = new Vector2(2f, 3f);
            orb.Initialize(
                bossCenter: bossCenterGo.transform,
                heroHeadStart: heroHead,
                angleOffsetRad: 0f,
                orbitRadius: SoulOrbEntity.DefaultOrbitRadiusUnits,
                angularSpeedRadPerSec: SoulOrbEntity.DefaultNormalAngularSpeedRadPerSec);

            // Spawn position drops by 18 px = 0.5625u below heroHeadStart (Death.hx:3463)
            Assert.AreEqual(heroHead.x, orb.Position.x, 1e-4f);
            Assert.AreEqual(heroHead.y - 0.5625f, orb.Position.y, 1e-4f);
            Assert.IsFalse(orb.IsEasedIn);
            Assert.AreEqual(3.0f, orb.CurrentAngularSpeedRadPerSec, 1e-4f);

            // Step 0.75s (half of 1.5s ease) -> still easing in
            const float tick60Hz = 1f / 60f;
            for (int i = 0; i < 45; i++)
            {
                orb.Tick(tick60Hz);
            }

            Assert.IsFalse(orb.IsEasedIn);
            Assert.AreEqual(2.25f, orb.CurrentRadius, 1e-4f);

            // Finish remaining 0.75s (total 1.5s) -> eased into exact 2.25u orbit around bossCenter
            for (int i = 0; i < 45; i++)
            {
                orb.Tick(tick60Hz);
            }

            Assert.IsTrue(orb.IsEasedIn);
            float distAfterEase = Vector2.Distance(orb.Position, bossCenterGo.transform.position);
            Assert.AreEqual(2.25f, distAfterEase, 1e-3f, "Orb must settle at exact 2.25u orbit radius after 1.5s.");

            // Verify 60 Hz 3.0 rad/s angular progression over 0.5s (= 1.5 rad)
            float angleBefore = orb.CurrentAngleRad;
            for (int i = 0; i < 30; i++)
            {
                orb.Tick(tick60Hz);
            }

            Assert.AreEqual(1.5f, orb.CurrentAngleRad - angleBefore, 1e-3f);
            Assert.AreEqual(2.25f, Vector2.Distance(orb.Position, bossCenterGo.transform.position), 1e-3f);

            // Begin 4.0s spiral into chestAnchor at 12.0 rad/s
            orb.BeginSpiral(chestAnchorGo.transform, duration: 4.0f);
            Assert.IsTrue(orb.IsSpiraling);
            Assert.AreEqual(12.0f, orb.CurrentAngularSpeedRadPerSec, 1e-4f);

            // Advance 2.0s (halfway) -> angular delta = 24.0 rad, radius halved, spiralLerp = 0.5
            float spiralAngleStart = orb.CurrentAngleRad;
            for (int i = 0; i < 120; i++)
            {
                orb.Tick(tick60Hz);
            }

            Assert.AreEqual(24.0f, orb.CurrentAngleRad - spiralAngleStart, 1e-2f);
            Assert.AreEqual(1.125f, orb.CurrentRadius, 1e-3f);
            Assert.AreEqual(0.5f, orb.SpiralLerpRatio, 1e-3f);

            // Advance final 2.0s -> radius collapses to 0 and position converges to chestAnchor
            for (int i = 0; i < 120; i++)
            {
                orb.Tick(tick60Hz);
            }

            Assert.AreEqual(0f, orb.CurrentRadius, 1e-4f);
            Assert.AreEqual(1f, orb.SpiralLerpRatio, 1e-4f);
            Assert.AreEqual(chestAnchorGo.transform.position.x, orb.Position.x, 1e-3f);
            Assert.AreEqual(chestAnchorGo.transform.position.y, orb.Position.y, 1e-3f);
        }

        [Test]
        public void SoulOrbEntity_IntegratesWithDeathSoulTracker_WithoutDoubleDroppingSpawnY()
        {
            BossDeathData data = Track(ScriptableObject.CreateInstance<BossDeathData>());
            var tracker = new DeathSoulTracker(data);
            tracker.OrbSpawner = (slotIndex, spawnOrigin) =>
            {
                var go = Track(new GameObject($"TrackedOrb_{slotIndex}"));
                return go.AddComponent<SoulOrbEntity>();
            };

            Vector2 heroHead = new Vector2(1f, 5f);
            Vector2 bossCenter = new Vector2(10f, 5f);
            int stolen = tracker.StealSoul(2, heroHead, bossCenter);

            Assert.AreEqual(2, stolen);
            Assert.AreEqual(2, tracker.ActiveOrbs.Count);

            var orb0 = tracker.ActiveOrbs[0] as SoulOrbEntity;
            Assert.IsNotNull(orb0);
            Assert.IsFalse(orb0.AutoTickInUnityLifecycle, "ConfigureOrb must disable AutoTick to prevent double-ticking.");
            Assert.AreEqual(heroHead.y - 0.5625f, orb0.SpawnPosition.y, 1e-4f,
                "ConfigureOrb must NOT double-drop spawnPos already dropped by DeathSoulTracker.");

            tracker.TickOrbs(1.5f, bossCenter, bossCenter + Vector2.up);
            Assert.IsTrue(orb0.IsEasedIn);
            Assert.AreEqual(2.25f, Vector2.Distance(orb0.Position, bossCenter), 1e-3f);

            tracker.ClearAll();
            Assert.AreEqual(0, tracker.SoulLevel);
            Assert.AreEqual(0, tracker.ActiveOrbs.Count);
        }

        [Test]
        public void PoAdvisory6_ChestTrackClipWrapsModuloLength_AndBossDamagePopupCleansActiveOnDestroy()
        {
            var clip = new BossDeathData.ChestTrackClip(
                "idle",
                new[]
                {
                    new Vector2(0.1f, 0.2f),
                    new Vector2(0.3f, 0.4f),
                    new Vector2(0.5f, 0.6f)
                });

            // Negative clamps to 0; non-negative wraps modulo length
            Assert.AreEqual(new Vector2(0.1f, 0.2f), clip.GetOffset(-5, 1));
            Assert.AreEqual(new Vector2(0.1f, 0.2f), clip.GetOffset(0, 1));
            Assert.AreEqual(new Vector2(0.3f, 0.4f), clip.GetOffset(4, 1));
            Assert.AreEqual(new Vector2(-0.5f, 0.6f), clip.GetOffset(5, -1));

            // BossDamagePopup.OnDestroy removes unexpectedly destroyed active popup from s_active
            // (Unity EditMode does not auto-invoke MonoBehaviour.OnDestroy on non-[ExecuteAlways] objects,
            // so verify the method exists and removes the active entry when Unity invokes it in PlayMode.)
            BossDamagePopup.ClearPoolForTests();
            BossDamagePopup popup = BossDamagePopup.Spawn(Vector3.zero, 42, 1, isCritical: false);
            Assert.IsNotNull(popup);
            Assert.AreEqual(1, BossDamagePopup.ActiveCount);

            MethodInfo onDestroy = typeof(BossDamagePopup).GetMethod(
                "OnDestroy",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(onDestroy, "BossDamagePopup must declare private void OnDestroy().");
            onDestroy.Invoke(popup, null);
            Object.DestroyImmediate(popup.gameObject);
            Assert.AreEqual(0, BossDamagePopup.ActiveCount, "OnDestroy must remove destroyed popup from s_active.");
        }

        [Test]
        public void DeathScytheAndSickle_DoNotApplyProceduralZRotationDuringSpinTicks()
        {
            // 1. DeathScytheEntity: multi-frame DeathScythe_Spin.anim drives rotation; Visual localRotation stays identity!
            var scytheGo = Track(new GameObject("DeathScythe_NoProceduralSpin"));
            var visualGo = new GameObject("Visual");
            visualGo.transform.SetParent(scytheGo.transform, false);
            visualGo.transform.localRotation = Quaternion.Euler(0f, 0f, 33f);
            SpriteRenderer visualSr = visualGo.AddComponent<SpriteRenderer>();

            var backingAuraGo = new GameObject("BackingAura");
            backingAuraGo.transform.SetParent(scytheGo.transform, false);
            SpriteRenderer backingAuraSr = backingAuraGo.AddComponent<SpriteRenderer>();

            var scythe = scytheGo.AddComponent<DeathScytheEntity>();
            scythe.AutoTickInUnityLifecycle = false;
            SetPrivateField(scythe, "_visualTransform", visualGo.transform);
            SetPrivateField(scythe, "_backingAuraRenderer", backingAuraSr);

            // Facing left (-1): both Visual and BackingAura flip cleanly without procedural Z rotation
            scythe.Initialize(new Vector2(6f, 3f), new Vector2(-6f, 3f), DeathScytheEntity.DefaultSpeedUnitsPerSec, 20, 0);
            for (int i = 0; i < 20; i++)
            {
                scythe.Tick(0.05f);
            }

            Assert.AreEqual(0f, Quaternion.Angle(Quaternion.identity, visualGo.transform.localRotation), 1e-3f,
                "DeathScytheEntity must NOT apply procedural Z rotation on top of DeathScythe_Spin.anim.");
            Assert.IsTrue(visualSr.flipX, "DeathScytheEntity Visual must flipX when thrown left.");
            Assert.IsTrue(backingAuraSr.flipX, "DeathScytheEntity BackingAura must sync flipX with facing direction.");

            // 2. DeathSickleEntity: Initialize resets any stale rotation to identity and never rotates Z during fade-in/dash
            var targetGo = Track(new GameObject("SickleTarget"));
            targetGo.transform.position = new Vector3(8f, 2f, 0f);

            var sickleGo = Track(new GameObject("DeathSickle_NoProceduralSpin"));
            var sickleVisGo = new GameObject("Visual");
            sickleVisGo.transform.SetParent(sickleGo.transform, false);
            sickleVisGo.transform.localRotation = Quaternion.Euler(0f, 0f, 75f);
            SpriteRenderer sickleSr = sickleVisGo.AddComponent<SpriteRenderer>();

            var sickle = sickleGo.AddComponent<DeathSickleEntity>();
            sickle.AutoTickInUnityLifecycle = false;
            sickle.DestroyGameObjectOnDeath = false;
            sickle.RandomRange = (min, max) => (min + max) * 0.5f;
            SetPrivateField(sickle, "_spriteRenderer", sickleSr);

            sickle.Initialize(Vector2.zero, targetGo.transform, DeathSickleEntity.DefaultSpeedUnitsPerSec, 14, 0);
            Assert.AreEqual(0f, Quaternion.Angle(Quaternion.identity, sickleVisGo.transform.localRotation), 1e-3f,
                "DeathSickleEntity.Initialize must reset localRotation to identity for pooled reuse.");

            for (int i = 0; i < 60; i++)
            {
                sickle.Tick(0.05f);
            }

            Assert.AreEqual(0f, Quaternion.Angle(Quaternion.identity, sickleVisGo.transform.localRotation), 1e-3f,
                "DeathSickleEntity must NOT apply procedural Z rotation on top of DeathSickle_Spin.anim.");
        }

        [Test]
        public void DeathSickleEntity_SyncsWorldTransformEveryTickDuringFadeInAndPause()
        {
            var targetGo = Track(new GameObject("SickleSyncTarget"));
            targetGo.transform.position = new Vector3(4f, 3f, 0f);

            var sickleGo = Track(new GameObject("DeathSickle_SyncTest"));
            var sickle = sickleGo.AddComponent<DeathSickleEntity>();
            sickle.AutoTickInUnityLifecycle = false;
            sickle.DestroyGameObjectOnDeath = false;
            sickle.RandomRange = (min, max) => (min + max) * 0.5f;

            Vector2 spawnPos = new Vector2(-2f, 3f);
            sickle.Initialize(spawnPos, targetGo.transform, DeathSickleEntity.DefaultSpeedUnitsPerSec, 14, 0);
            Assert.IsTrue(sickle.IsFadingIn);

            // Perturb transform during fade-in -> Tick must resync transform to logical _position
            sickleGo.transform.position = new Vector3(99f, -42f, 0f);
            sickle.Tick(0.10f);
            Assert.IsTrue(sickle.IsFadingIn);
            Assert.AreEqual(sickle.Position.x, sickleGo.transform.position.x, 1e-4f,
                "DeathSickleEntity must sync transform.position during fade-in (VFX-14).");
            Assert.AreEqual(sickle.Position.y, sickleGo.transform.position.y, 1e-4f,
                "DeathSickleEntity must sync transform.position during fade-in (VFX-14).");

            // Advance past 1.0s fade-in into pause phase (!IsFadingIn && !IsDashing)
            for (int i = 0; i < 20 && sickle.IsFadingIn; i++)
            {
                sickle.Tick(0.05f);
            }

            Assert.IsFalse(sickle.IsFadingIn);
            Assert.IsFalse(sickle.IsDashing, "Sickle should enter initial pause delay before first dash.");

            // Perturb transform during pause -> Tick must resync transform to logical _position
            sickleGo.transform.position = new Vector3(-77f, 55f, 0f);
            sickle.Tick(0.05f);
            Assert.AreEqual(sickle.Position.x, sickleGo.transform.position.x, 1e-4f,
                "DeathSickleEntity must sync transform.position during pause between dashes (VFX-14).");
            Assert.AreEqual(sickle.Position.y, sickleGo.transform.position.y, 1e-4f,
                "DeathSickleEntity must sync transform.position during pause between dashes (VFX-14).");
        }

        [Test]
        public void SoulOrbAndDeathChain_DoNotDoubleTickHaloPulses()
        {
            // 1. SoulOrbEntity with AutoTickInUnityLifecycle == false: Update() must NOT tick halo pulse a second time!
            var bossCenterGo = Track(new GameObject("OrbPulseBossCenter"));
            bossCenterGo.transform.position = new Vector3(4f, 3f, 0f);

            var orbGo = Track(new GameObject("SoulOrb_HaloPulseTest"));
            var orbHaloGo = new GameObject("OrbHalo");
            orbHaloGo.transform.SetParent(orbGo.transform, false);
            var orb = orbGo.AddComponent<SoulOrbEntity>();
            orb.AutoTickInUnityLifecycle = false;
            SetPrivateField(orb, "_orbHaloTransform", orbHaloGo.transform);

            orb.Initialize(bossCenterGo.transform, Vector2.zero, 0f, SoulOrbEntity.DefaultOrbitRadiusUnits, SoulOrbEntity.DefaultNormalAngularSpeedRadPerSec, easeDurationSeconds: 0f);
            orb.TickOrb(0.02f, bossCenterGo.transform.position, bossCenterGo.transform.position);
            int orbTicksAfterTickOrb = orb.HaloPulseTickCount;
            Assert.AreEqual(1, orbTicksAfterTickOrb, "Single TickOrb call should increment HaloPulseTickCount exactly once.");

            MethodInfo orbUpdate = typeof(SoulOrbEntity).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(orbUpdate);
            orbUpdate.Invoke(orb, null);
            Assert.AreEqual(orbTicksAfterTickOrb, orb.HaloPulseTickCount,
                "SoulOrbEntity.Update() must NOT double-tick StepHaloPulse when AutoTickInUnityLifecycle is false (VFX-17).");

            // 2. DeathChainEntity with AutoTickInUnityLifecycle == true & GrabHold visible: single Update() ticks pulse at most once!
            var targetGo = Track(new GameObject("ChainPulseTarget"));
            targetGo.transform.position = Vector3.zero;

            var chainGo = Track(new GameObject("DeathChain_HaloPulseTest"));
            var grabHoldGo = new GameObject("GrabHoldVisual");
            grabHoldGo.transform.SetParent(chainGo.transform, false);
            SpriteRenderer grabHoldSr = grabHoldGo.AddComponent<SpriteRenderer>();

            var grabAuraGo = new GameObject("GrabAuraHalo");
            grabAuraGo.transform.SetParent(grabHoldGo.transform, false);
            SpriteRenderer grabAuraSr = grabAuraGo.AddComponent<SpriteRenderer>();

            var chain = chainGo.AddComponent<DeathChainEntity>();
            chain.AutoTickInUnityLifecycle = true;
            chain.SelfCleanWhenTargetDead = false;
            chain.SuppressGrabEffects = true;
            SetPrivateField(chain, "_grabHoldRenderer", grabHoldSr);
            SetPrivateField(chain, "_grabAuraHalo", grabAuraSr);

            chain.Initialize(new Vector2(0.1f, 0f), targetGo.transform, 0f, null, Vector2.zero);
            chain.Tick(0.05f);
            Assert.IsTrue(chain.HasGrabbed);
            chain.ShowGrabHold(Vector2.zero, 1);

            int chainTicksBefore = chain.GrabAuraPulseTickCount;
            MethodInfo chainUpdate = typeof(DeathChainEntity).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(chainUpdate);
            chainUpdate.Invoke(chain, null);
            int delta = chain.GrabAuraPulseTickCount - chainTicksBefore;
            Assert.LessOrEqual(delta, 1,
                $"DeathChainEntity.Update() must tick StepGrabAuraPulse at most once per frame, observed {delta} (VFX-17).");
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Missing private field '{fieldName}' on {target.GetType().Name}.");
            field.SetValue(target, value);
        }

        private GameObject CreateTargetWithHealth(Vector2 pos, int maxHp, out Health health)
        {
            var go = Track(new GameObject("TestTarget"));
            go.layer = TargetTestLayer;
            go.transform.position = new Vector3(pos.x, pos.y, 0f);
            var col = go.AddComponent<BoxCollider2D>();
            col.size = new Vector2(0.5f, 0.5f);
            health = go.AddComponent<Health>();
            health.Initialize(maxHp, invulnerabilityAfterHit: 0f);
            return go;
        }

        private GameObject CreateWallCollider(Vector2 pos, Vector2 size)
        {
            var go = Track(new GameObject("TestWall"));
            go.layer = WallTestLayer;
            go.transform.position = new Vector3(pos.x, pos.y, 0f);
            var col = go.AddComponent<BoxCollider2D>();
            col.size = size;
            return go;
        }

        private T Track<T>(T obj) where T : Object
        {
            _created.Add(obj);
            return obj;
        }
    }
}
