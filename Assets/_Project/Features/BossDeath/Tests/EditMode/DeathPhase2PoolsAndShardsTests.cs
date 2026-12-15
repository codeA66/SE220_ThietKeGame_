using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using DeadCells.Combat;
using DeadCells.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DeadCells.BossDeath.Tests
{
    public sealed class DeathPhase2PoolsAndShardsTests
    {
        private static readonly Action<StormShardEntity, bool> NoOpShardDeactivated = (_, __) => { };
        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();
        private BossSubEntityPools _pools;
        private GameObject _root;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("__DeathPhase2PoolsTests");
            _created.Add(_root);
            _pools = new BossSubEntityPools();
        }

        [TearDown]
        public void TearDown()
        {
            _pools?.Dispose();
            _pools = null;

            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_created[i]);
                }
            }

            _created.Clear();
            Physics2D.SyncTransforms();
        }

        [Test]
        public void Prewarm_CreatesExactCounts_EnforcesHardCaps_AndAllocatesZeroNewInstancesOnReuse()
        {
            _pools.Prewarm(_root.transform);

            Assert.IsTrue(_pools.IsPrewarmed);
            Assert.AreEqual(4, _pools.PooledStormShardCount);
            Assert.AreEqual(6, _pools.PooledLightningPillarCount);
            Assert.AreEqual(6, _pools.PooledEclipseBladeCount);
            Assert.AreEqual(6, _pools.PooledAfterimageCount);
            Assert.AreEqual(2, _pools.PooledSafeRingCount);
            Assert.AreEqual(0, _pools.TotalActiveCount);

            // Rent & return 50 times on StormShard within hard cap 4 -> zero additional creations beyond 4
            for (int cycle = 0; cycle < 50; cycle++)
            {
                StormShardEntity shard = _pools.RentStormShard();
                shard.Activate(new Vector2(cycle % 4, 2f), radiusUnits: 0.55f, lifetimeSeconds: 8.0f);
                Assert.IsTrue(shard.IsActiveInPool);
                shard.ReturnToPool();
                Assert.IsFalse(shard.IsActiveInPool);
            }

            Assert.AreEqual(4, _pools.TotalStormShardsCreated, "Expected zero extra instantiations on reuse cycles.");
            Assert.AreEqual(0, _pools.ActiveStormShardCount);

            // Overflow beyond hard cap recycles oldest active safely without exceeding caps 4 / 8 / 2
            for (int i = 0; i < 8; i++)
            {
                StormShardEntity shard = _pools.RentStormShard();
                shard.Activate(new Vector2(i, 2f), radiusUnits: 0.55f, lifetimeSeconds: 8.0f);
            }

            Assert.AreEqual(BossSubEntityPools.StormShardHardCap, _pools.TotalStormShardsCreated);
            Assert.AreEqual(BossSubEntityPools.StormShardHardCap, _pools.ActiveStormShardCount);

            var activeBlades = new List<EclipseBladeProjectile>();
            for (int i = 0; i < 12; i++)
            {
                EclipseBladeProjectile blade = _pools.RentEclipseBlade();
                blade.Activate(new Vector2(i, 2f), Vector2.right * 15.5f, new Vector2(1.8f, 0.9f), 2f, 22, 1 << 7);
                activeBlades.Add(blade);
            }

            Assert.AreEqual(BossSubEntityPools.EclipseBladeHardCap, _pools.TotalEclipseBladesCreated);
            Assert.AreEqual(BossSubEntityPools.EclipseBladeHardCap, _pools.ActiveEclipseBladeCount);

            for (int i = 0; i < 5; i++)
            {
                EclipseSafeRingOverlay ring = _pools.RentSafeRing();
                ring.Activate(Vector2.zero, radiusUnits: 2.6f, durationSeconds: 0.5f, Color.red);
            }

            Assert.AreEqual(BossSubEntityPools.SafeRingHardCap, _pools.TotalSafeRingsCreated);
            Assert.AreEqual(BossSubEntityPools.SafeRingHardCap, _pools.ActiveSafeRingCount);
        }

        [Test]
        public void StormShardEntity_Has1HpHurtbox_DealsZeroContactDamage_DrainsCharge_AndRefundsArrowOnShatter()
        {
            _pools.Prewarm(_root.transform);

            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(0f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");
            PlayerBow bow = player.Controller.GetComponent<PlayerBow>();
            Assert.IsNotNull(bow);
            int initialAmmo = bow.Ammo;

            // Align shard squarely in horizontal arrow corridor from player muzzle so real RecoverableArrow physics hit it
            Vector2 muzzleOffset = bow.Data.GetMuzzleOffset(crouching: false);
            Vector2 shardPos = new Vector2(muzzleOffset.x + 2.0f, muzzleOffset.y);
            StormShardEntity shard = _pools.RentStormShard();
            int stormCharge = 3;
            bool shatterObserved = false;

            shard.Activate(
                spawnPos: shardPos,
                radiusUnits: 0.55f,
                lifetimeSeconds: 8.0f,
                playerBow: bow,
                onDeactivated: (_, shatteredByPlayer) =>
                {
                    shatterObserved = shatteredByPlayer;
                    if (shatteredByPlayer)
                    {
                        stormCharge = Mathf.Max(0, stormCharge - 1);
                    }
                });
            Physics2D.SyncTransforms();

            shard.IgniteConductiveArc(
                targetPoint: new Vector2(0f, 1.0f),
                telegraphSeconds: 0.42f,
                damage: 12,
                playerMask: 1 << BossDeathPlayerTestHarness.PlayerLayer);
            Assert.IsTrue(shard.IsArcTelegraphing);
            Assert.AreEqual(1, shard.Health.Max);

            // Contact check: ticking active shard deals ZERO contact damage to player
            int hpBefore = player.Health.Current;
            _pools.TickAll(0.10f);
            Assert.AreEqual(hpBefore, player.Health.Current, "Storm Shards must deal zero contact damage.");

            // Fire real bow shot straight into shard collider & step RecoverableArrow FixedUpdate WITHOUT ResetShots()
            Assert.IsTrue(bow.TryFire(player.Controller.transform.position, facing: 1, crouching: false, bow.GetNextShot()));
            Assert.AreEqual(initialAmmo - 1, bow.Ammo);

            RecoverableArrow[] arrows = UnityEngine.Object.FindObjectsByType<RecoverableArrow>();
            RecoverableArrow liveArrow = null;
            for (int i = 0; i < arrows.Length; i++)
            {
                if (arrows[i] != null && arrows[i].gameObject.activeInHierarchy)
                {
                    liveArrow = arrows[i];
                    break;
                }
            }

            Assert.IsNotNull(liveArrow, "Expected an active launched RecoverableArrow in scene.");

            for (int step = 0; step < 30 && shard.IsActiveInPool; step++)
            {
                Physics2D.SyncTransforms();
                BossDeathPlayerTestHarness.InvokePrivateMethod(liveArrow, "FixedUpdate");
            }

            // Real arrow collision shattered the 1 HP shard, drained -1 Storm Charge, cancelled arc,
            // AND automatically recalled/refunded ammo without calling bow.ResetShots().
            Assert.IsTrue(shatterObserved, "Live RecoverableArrow hit should shatter 1 HP StormShard.");
            Assert.AreEqual(2, stormCharge);
            Assert.IsFalse(shard.IsArcTelegraphing);
            Assert.IsFalse(shard.IsActiveInPool);
            Assert.IsFalse(liveArrow.gameObject.activeSelf, "Recalled arrow must return cleanly to bow pool.");
            Assert.AreEqual(initialAmmo, bow.Ammo, "Shattering StormShard with Bow must automatically refund ammo without ResetShots().");
        }

        [Test]
        public void SkyLightningPillar_HonorsPlayerDodgeFilter_AndDisablesLightAndColliderOnReturn()
        {
            _pools.Prewarm(_root.transform);

            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(3.0f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");
            Physics2D.SyncTransforms();

            SkyLightningPillarEntity pillar = _pools.RentLightningPillar();
            Assert.AreEqual(16, pillar.BoltPointCapacity);

            // Add Light2D to verify ReturnToPool disables it cleanly
            Light2D light = pillar.gameObject.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Point;

            int strikeCount = 0;
            pillar.Activate(
                groundBasePosition: new Vector2(3.0f, 0f),
                widthUnits: 2.2f,
                heightUnits: 15.0f,
                telegraphSeconds: 0.20f,
                activeSeconds: 0.22f,
                damage: 26,
                targetMask: 1 << BossDeathPlayerTestHarness.PlayerLayer,
                rng: new SeededGameRandom(99u),
                onStrikeBegan: _ => strikeCount++);

            Assert.IsTrue(pillar.IsTelegraphing);
            Assert.IsFalse(pillar.StrikeCollider.enabled, "Strike collider must remain disabled during telegraph.");

            // Negative control: veto hits via Player DamageFilter (i-frames parity) -> zero HP loss
            int hpBefore = player.Health.Current;
            player.Health.DamageFilter = _ => false;
            _pools.TickAll(0.25f); // enters strike state and evaluates overlap
            Assert.AreEqual(1, strikeCount);
            Assert.IsTrue(pillar.IsStriking);
            Assert.IsTrue(pillar.StrikeCollider.enabled);
            Assert.AreEqual(hpBefore, player.Health.Current, "SkyLightningPillar must strictly honor Player DamageFilter (zero BypassDamageFilter).");

            // Check ReturnToPool disables Light2D and collider immediately
            pillar.ReturnToPool();
            Assert.IsFalse(pillar.IsActiveInPool);
            Assert.IsFalse(pillar.StrikeCollider.enabled);
            Assert.IsFalse(light.enabled);
            Assert.IsFalse(pillar.gameObject.activeSelf);

            // Positive control without veto hits once on strike
            player.Health.DamageFilter = null;
            SkyLightningPillarEntity pillar2 = _pools.RentLightningPillar();
            pillar2.Activate(
                groundBasePosition: new Vector2(3.0f, 0f),
                widthUnits: 2.2f,
                heightUnits: 15.0f,
                telegraphSeconds: 0.10f,
                activeSeconds: 0.22f,
                damage: 26,
                targetMask: 1 << BossDeathPlayerTestHarness.PlayerLayer,
                rng: new SeededGameRandom(7u));
            _pools.TickAll(0.15f);
            Assert.AreEqual(hpBefore - 26, player.Health.Current);
        }

        [Test]
        public void EclipseBladeProjectile_SnapsPositionAndClearsTrailBeforeActivation_FiresWallHitCallback()
        {
            _pools.Prewarm(_root.transform);

            EclipseBladeProjectile blade = _pools.RentEclipseBlade();
            blade.Activate(
                origin: new Vector2(-10f, 2f),
                velocity: new Vector2(15.5f, 0f),
                hitboxSize: new Vector2(1.8f, 0.9f),
                lifetimeSeconds: 1.0f,
                damage: 22,
                targetMask: 1 << BossDeathPlayerTestHarness.PlayerLayer);

            Assert.AreEqual(-10f, blade.PositionAtLastPreEnableClear.x, 1e-4f);
            Assert.GreaterOrEqual(blade.TrailClearCount, 2);

            blade.ReturnToPool();
            int clearsAfterReturn = blade.TrailClearCount;

            // Re-rent pooled blade, reactivate on arena right wing, and verify snap precedes clear
            EclipseBladeProjectile reusedBlade = _pools.RentEclipseBlade();
            Assert.AreSame(blade, reusedBlade, "Pool must reuse the just-returned blade instance cleanly.");
            bool wallHitFired = false;
            Vector2 wallHitPos = Vector2.zero;
            reusedBlade.Activate(
                origin: new Vector2(11.5f, 2.4f),
                velocity: new Vector2(15.5f, 0f),
                hitboxSize: new Vector2(1.8f, 0.9f),
                lifetimeSeconds: 2.0f,
                damage: 22,
                targetMask: 1 << BossDeathPlayerTestHarness.PlayerLayer,
                clampToArenaXBounds: true,
                arenaLeftX: -12.75f,
                arenaRightX: 12.75f,
                onWallHit: (_, pos) =>
                {
                    wallHitFired = true;
                    wallHitPos = pos;
                });

            Assert.AreEqual(11.5f, reusedBlade.PositionAtLastPreEnableClear.x, 1e-4f,
                "Pooled projectile must snap transform position before clearing TrailRenderer and enabling GameObject.");
            Assert.Greater(reusedBlade.TrailClearCount, clearsAfterReturn);

            _pools.TickAll(0.10f);
            Assert.IsTrue(wallHitFired);
            Assert.AreEqual(12.75f, wallHitPos.x, 1e-4f);
            Assert.IsFalse(reusedBlade.IsActiveInPool);
        }

        [Test]
        public void EclipseAfterimage_FadesViaMaterialPropertyBlockOnly_NeverClonesMaterial()
        {
            _pools.Prewarm(_root.transform);
            EclipseAfterimageEntity afterimage = _pools.RentAfterimage();
            Material sharedBefore = afterimage.SpriteRenderer.sharedMaterial;

            afterimage.Activate(
                position: new Vector2(2f, 3f),
                sprite: null,
                flipX: true,
                initialTint: new Color(0.96f, 0.62f, 0f, 0.80f),
                fadeDurationSeconds: 0.40f);

            _pools.TickAll(0.20f);
            Assert.AreSame(sharedBefore, afterimage.SpriteRenderer.sharedMaterial,
                "Afterimage must never clone renderer.material during fade.");
            Assert.AreEqual(0.40f, afterimage.CurrentTint.a, 1e-3f);

            _pools.TickAll(0.25f);
            Assert.IsFalse(afterimage.IsActiveInPool);
            Assert.AreSame(sharedBefore, afterimage.SpriteRenderer.sharedMaterial);
        }

        [Test]
        public void SafeRingOverlayAndReturnAllToPool_LeavesZeroActiveEntities()
        {
            _pools.Prewarm(_root.transform);

            StormShardEntity shard = _pools.RentStormShard();
            shard.Activate(new Vector2(-2f, 1.6f));
            SkyLightningPillarEntity pillar = _pools.RentLightningPillar();
            pillar.Activate(new Vector2(2f, 0f), 2.2f, 15f, 0.5f, 0.22f, 26, 1 << 7);
            EclipseBladeProjectile blade = _pools.RentEclipseBlade();
            blade.Activate(new Vector2(0f, 2.4f), Vector2.left * 10f, new Vector2(1.8f, 0.9f), 1.5f, 22, 1 << 7);
            EclipseAfterimageEntity afterimage = _pools.RentAfterimage();
            afterimage.Activate(Vector2.zero, null, false, Color.white, 0.5f);
            EclipseSafeRingOverlay ring = _pools.RentSafeRing();
            ring.Activate(new Vector2(0f, 0f), radiusUnits: 6.5f, durationSeconds: 0.85f, Color.red);

            Assert.AreEqual(65, ring.VertexCapacity);
            Assert.AreEqual(65, ring.LineRenderer.positionCount);
            Assert.AreEqual(5, _pools.TotalActiveCount);

            _pools.ReturnAllToPool();

            Assert.AreEqual(0, _pools.TotalActiveCount, "AbortAndCleanup() pool reset must leave 0 active entities.");
            Assert.IsFalse(shard.IsActiveInPool);
            Assert.IsFalse(pillar.IsActiveInPool);
            Assert.IsFalse(blade.IsActiveInPool);
            Assert.IsFalse(afterimage.IsActiveInPool);
            Assert.IsFalse(ring.IsActiveInPool);
            Assert.IsFalse(ring.LineRenderer.enabled);
        }

        [Test]
        public void Phase2StaticSourceAudit_ZeroBypassInvulnerability_ZeroWaitAsync_ZeroMaterialClone()
        {
            string phase2Root = Path.GetFullPath(Path.Combine(
                Application.dataPath, "_Project", "Features", "BossDeath", "Scripts", "Phase2"));
            Assert.IsTrue(Directory.Exists(phase2Root));

            string[] files = Directory.GetFiles(phase2Root, "*.cs", SearchOption.AllDirectories);
            Assert.GreaterOrEqual(files.Length, 9, "Expected T03 + T04 Phase 2 C# files on disk.");

            var materialCloneRegex = new Regex(@"\.\s*material\b(?!PropertyBlock)", RegexOptions.CultureInvariant);

            for (int i = 0; i < files.Length; i++)
            {
                string src = File.ReadAllText(files[i]);
                Assert.IsFalse(src.Contains("BypassInvulnerability"), $"Forbidden BypassInvulnerability in {files[i]}");
                Assert.IsFalse(src.Contains("BypassDamageFilter"), $"Forbidden BypassDamageFilter in {files[i]}");
                Assert.IsFalse(src.Contains("Awaitable.WaitForSecondsAsync"), $"Forbidden WaitForSecondsAsync in {files[i]}");
                Assert.IsFalse(materialCloneRegex.IsMatch(src), $"Forbidden .material access in {files[i]}");
            }
        }

        [Test]
        public void StormShardEntity_ConductiveArcHonorsDamageFilter_DealsDamage_AndExpiresWithoutChargeDrain()
        {
            _pools.Prewarm(_root.transform);

            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(0f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");
            Physics2D.SyncTransforms();

            // 1. Arc strike respects Player DamageFilter (i-frames parity)
            StormShardEntity blockedShard = _pools.RentStormShard();
            blockedShard.Activate(new Vector2(-2.0f, 0.8f), radiusUnits: 0.55f, lifetimeSeconds: 8.0f);
            blockedShard.IgniteConductiveArc(
                targetPoint: new Vector2(2.0f, 0.8f),
                telegraphSeconds: 0.42f,
                damage: 12,
                playerMask: 1 << BossDeathPlayerTestHarness.PlayerLayer);

            int hpBefore = player.Health.Current;
            player.Health.DamageFilter = _ => false;
            _pools.TickAll(0.45f);
            Assert.AreEqual(hpBefore, player.Health.Current, "Conductive arc must honor Player DamageFilter.");

            // 2. Unblocked conductive arc deals configured 12 dmg cleanly & shard expires naturally at 8.0s without shatter charge drain
            player.Health.DamageFilter = null;
            int expiredCallbacks = 0;
            bool wasShattered = false;
            StormShardEntity activeShard = _pools.RentStormShard();
            activeShard.Activate(
                spawnPos: new Vector2(-2.0f, 0.8f),
                radiusUnits: 0.55f,
                lifetimeSeconds: 1.0f,
                onDeactivated: (_, shattered) =>
                {
                    expiredCallbacks++;
                    wasShattered = shattered;
                });
            activeShard.IgniteConductiveArc(
                targetPoint: new Vector2(2.0f, 0.8f),
                telegraphSeconds: 0.42f,
                damage: 12,
                playerMask: 1 << BossDeathPlayerTestHarness.PlayerLayer);

            _pools.TickAll(0.45f);
            Assert.AreEqual(hpBefore - 12, player.Health.Current);

            _pools.TickAll(0.65f);
            Assert.IsFalse(activeShard.IsActiveInPool);
            Assert.AreEqual(1, expiredCallbacks);
            Assert.IsFalse(wasShattered, "Natural lifetime expiry must report shatteredByPlayer=false (no Storm Charge drain).");
        }

        [Test]
        public void PoolSteadyState_RentActivateTickReturn_AllocatesZeroManagedBytes()
        {
            _pools.Prewarm(_root.transform);

            // Warmup all 5 lanes + MPB + cached delegate + HashSet capacity
            for (int w = 0; w < 6; w++)
            {
                StepAllPoolLanesOnce(expireShardNaturally: w % 2 == 1);
            }

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int cycle = 0; cycle < 50; cycle++)
            {
                StepAllPoolLanesOnce(expireShardNaturally: cycle % 2 == 1);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;

            Assert.AreEqual(0L, allocated, $"Expected 0 B steady-state GC allocation across 50 pool cycles, saw {allocated} B.");
        }

        private void StepAllPoolLanesOnce(bool expireShardNaturally)
        {
            StormShardEntity shard = _pools.RentStormShard();
            shard.Activate(new Vector2(-2f, 2f), 0.55f, expireShardNaturally ? 0.10f : 8.0f, null, NoOpShardDeactivated);
            SkyLightningPillarEntity pillar = _pools.RentLightningPillar();
            pillar.Activate(new Vector2(2f, 0f), 2.2f, 15f, 0.50f, 0.22f, 26, 1 << 7);
            EclipseBladeProjectile blade = _pools.RentEclipseBlade();
            blade.Activate(new Vector2(0f, 2.4f), Vector2.right * 10f, new Vector2(1.8f, 0.9f), 1.5f, 22, 1 << 7);
            EclipseAfterimageEntity afterimage = _pools.RentAfterimage();
            afterimage.Activate(Vector2.zero, null, false, Color.white, 0.50f);
            EclipseSafeRingOverlay ring = _pools.RentSafeRing();
            ring.Activate(Vector2.zero, 2.6f, 0.50f, Color.red);

            _pools.TickAll(0.12f);
            _pools.ReturnAllToPool();
        }

        [Test]
        public void SkyLightningPillar_WaveABStyleReset_NaturalExpiry_AndForceReturnReRentCleanState()
        {
            _pools.Prewarm(_root.transform);

            SkyLightningPillarEntity pillar = _pools.RentLightningPillar();
            pillar.Activate(
                groundBasePosition: new Vector2(2.5f, 0f),
                widthUnits: 2.2f,
                heightUnits: 15.0f,
                telegraphSeconds: 0.25f,
                activeSeconds: 0.22f,
                damage: 26,
                targetMask: 1 << BossDeathPlayerTestHarness.PlayerLayer,
                rng: new SeededGameRandom(17u));

            Assert.IsFalse(pillar.IsSecondaryWaveStyle, "Freshly activated pillar must default to Wave A (non-secondary) style.");
            Assert.IsNotNull(pillar.OuterCoronaBolt);
            Assert.IsNotNull(pillar.ForkLeft);
            Assert.IsNotNull(pillar.ForkRight);
            Assert.IsNotNull(pillar.VolumetricColumn);
            Assert.IsNotNull(pillar.GroundContactRing);

            pillar.SetTelegraphStyle(isSecondaryWave: true);
            Assert.IsTrue(pillar.IsSecondaryWaveStyle, "SetTelegraphStyle(true) must mark pillar as Stage 2B Wave B.");

            // Enter strike phase and verify ground-hitting layered rig is enabled
            _pools.TickAll(0.28f);
            Assert.IsTrue(pillar.IsStriking);
            Assert.IsTrue(pillar.OuterCoronaBolt.enabled);
            Assert.IsTrue(pillar.GroundContactRing.enabled);
            Assert.AreEqual(0f, pillar.GroundBasePosition.y, 1e-4f);

            // Natural expiry must reset all layered renderers, collider, and secondary-wave style cleanly
            _pools.TickAll(0.30f);
            Assert.IsFalse(pillar.IsActiveInPool);
            Assert.IsFalse(pillar.IsStriking);
            Assert.IsFalse(pillar.IsSecondaryWaveStyle, "Natural expiry must reset Wave B style.");
            Assert.IsFalse(pillar.StrikeCollider.enabled);
            Assert.IsFalse(pillar.OuterCoronaBolt.enabled);
            Assert.IsFalse(pillar.ForkLeft.enabled);
            Assert.IsFalse(pillar.ForkRight.enabled);
            Assert.IsFalse(pillar.VolumetricColumn.enabled);
            Assert.IsFalse(pillar.GroundContactRing.enabled);

            // Force-return mid-strike -> re-rent same instance without setting Wave B -> must be clean Wave A!
            SkyLightningPillarEntity reRented = _pools.RentLightningPillar();
            Assert.AreSame(pillar, reRented);
            reRented.Activate(
                groundBasePosition: new Vector2(-3.0f, 0f),
                widthUnits: 2.2f,
                heightUnits: 15.0f,
                telegraphSeconds: 0.15f,
                activeSeconds: 0.22f,
                damage: 26,
                targetMask: 1 << BossDeathPlayerTestHarness.PlayerLayer,
                rng: new SeededGameRandom(23u));
            reRented.SetTelegraphStyle(true);
            _pools.TickAll(0.18f);
            Assert.IsTrue(reRented.IsStriking);

            reRented.ReturnToPool();
            Assert.IsFalse(reRented.IsActiveInPool);
            Assert.IsFalse(reRented.IsSecondaryWaveStyle, "Force ReturnToPool must reset Wave B style.");
            Assert.IsFalse(reRented.OuterCoronaBolt.enabled);
            Assert.IsFalse(reRented.ForkLeft.enabled);
            Assert.IsFalse(reRented.ForkRight.enabled);
            Assert.IsFalse(reRented.VolumetricColumn.enabled);
            Assert.IsFalse(reRented.GroundContactRing.enabled);

            SkyLightningPillarEntity third = _pools.RentLightningPillar();
            Assert.AreSame(pillar, third);
            third.Activate(new Vector2(0f, 0f), 2.2f, 15.0f, 0.20f, 0.22f, 26, 1 << BossDeathPlayerTestHarness.PlayerLayer);
            Assert.IsFalse(third.IsSecondaryWaveStyle, "Re-rented pillar must not retain stale Wave B style.");
            Assert.IsTrue(third.IsTelegraphing);
            Assert.IsFalse(third.IsStriking);
        }

        [Test]
        public void EclipseSafeRingOverlay_CollapseBurstLifecycle_AndForceReturnCleanup()
        {
            _pools.Prewarm(_root.transform);

            EclipseSafeRingOverlay ring = _pools.RentSafeRing();
            ring.Activate(new Vector2(0f, 1.5f), radiusUnits: 6.5f, durationSeconds: 0.85f, Color.red, showDangerFill: true);
            Assert.IsTrue(ring.IsActiveInPool);
            Assert.IsFalse(ring.IsBursting);

            ring.TriggerCollapseBurst(0.55f);
            Assert.IsTrue(ring.IsBursting);
            _pools.TickAll(0.25f);
            Assert.IsTrue(ring.IsActiveInPool);
            Assert.IsTrue(ring.IsBursting);

            // Natural burst expiry returns cleanly to pool
            _pools.TickAll(0.35f);
            Assert.IsFalse(ring.IsActiveInPool);
            Assert.IsFalse(ring.IsBursting);
            Assert.IsFalse(ring.LineRenderer.enabled);

            // Force ReturnToPool mid-burst resets burst state cleanly for next rent
            EclipseSafeRingOverlay reused = _pools.RentSafeRing();
            Assert.AreSame(ring, reused);
            reused.Activate(new Vector2(0f, 1.5f), radiusUnits: 6.5f, durationSeconds: 0.85f, Color.red, showDangerFill: true);
            reused.TriggerCollapseBurst(0.55f);
            Assert.IsTrue(reused.IsBursting);
            reused.ReturnToPool();
            Assert.IsFalse(reused.IsActiveInPool);
            Assert.IsFalse(reused.IsBursting);
            Assert.IsFalse(reused.LineRenderer.enabled);
        }

        [Test]
        public void Prewarm_WaveB1LayeredVfxCycles_AllocatesZeroManagedBytes()
        {
            _pools.Prewarm(_root.transform);

            for (int w = 0; w < 6; w++)
            {
                StepLayeredWaveB1VfxCycle(w % 2 == 1);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int cycle = 0; cycle < 40; cycle++)
            {
                StepLayeredWaveB1VfxCycle(cycle % 2 == 1);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.AreEqual(0L, allocated, $"Expected 0 B steady-state GC across layered Wave B1 VFX cycles, saw {allocated} B.");
        }

        private void StepLayeredWaveB1VfxCycle(bool secondaryWave)
        {
            SkyLightningPillarEntity pillar = _pools.RentLightningPillar();
            pillar.Activate(new Vector2(1.5f, 0f), 2.2f, 15.0f, 0.12f, 0.15f, 26, 1 << 7);
            pillar.SetTelegraphStyle(secondaryWave);
            EclipseSafeRingOverlay ring = _pools.RentSafeRing();
            ring.Activate(new Vector2(0f, 1.5f), 6.5f, 0.40f, Color.red, showDangerFill: true);
            _pools.TickAll(0.14f);
            ring.TriggerCollapseBurst(0.25f);
            _pools.TickAll(0.10f);
            _pools.ReturnAllToPool();
        }
    }
}
