using System.Reflection;
using DeadCells.Combat;
using DeadCells.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DeadCells.Core.Tests
{
    public sealed class PlayerBowUpwardAimTests
    {
        private const int GroundLayer = 6;
        private const int PlayerLayer = 7;
        private const int EnemyLayer = 8;
        private const int OneWayLayer = 9;

        private const string BowDataPath = "Assets/_Project/Features/Combat/Data/Bow_StartBow.asset";
        private const string PlayerArrowPrefabPath = "Assets/_Project/Features/Player/Prefabs/Projectile_PlayerArrow.prefab";

        private static readonly Vector2 TestFeet = Vector2.zero;

        private GameObject _root;
        private PlayerBow _bow;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("__PlayerBowUpwardAimTestRoot");
            LayerMask enemyMask = 1 << EnemyLayer;
            LayerMask groundMask = (1 << GroundLayer) | (1 << OneWayLayer);
            _bow = CreateBowHarness(_root.transform, TestFeet, enemyMask, groundMask);
            Physics2D.SyncTransforms();
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null)
            {
                Object.DestroyImmediate(_root);
                _root = null;
            }

            _bow = null;
            Physics2D.SyncTransforms();
        }

        [Test]
        public void ResolveAimDirection_NoTarget_ReturnsHorizontalStraight()
        {
            Vector2 originRight = GetOrigin(TestFeet, 1, crouching: false);
            Vector2 dirRight = _bow.ResolveAimDirection(originRight, TestFeet, 1, crouching: false);
            AssertVectorApprox(Vector2.right, dirRight, 0.001f, "Right-facing shot with no targets must aim straight right.");

            Vector2 originLeft = GetOrigin(TestFeet, -1, crouching: false);
            Vector2 dirLeft = _bow.ResolveAimDirection(originLeft, TestFeet, -1, crouching: false);
            AssertVectorApprox(Vector2.left, dirLeft, 0.001f, "Left-facing shot with no targets must aim straight left.");
        }

        [Test]
        public void ResolveAimDirection_FlyingTargetAheadWithin50Deg_AimsUpwardAtCenter()
        {
            // Facing +1: target at origin + (4.5, 3.0) (~33.7 deg <= 50 deg)
            Vector2 originRight = GetOrigin(TestFeet, 1, crouching: false);
            Vector2 targetCenterRight = originRight + new Vector2(4.5f, 3.0f);
            GameObject rightTarget = CreateEnemyTarget("FlyingTargetRight", targetCenterRight, Vector2.zero, new Vector2(1f, 1f), out _);
            Physics2D.SyncTransforms();

            Vector2 expectedRight = (targetCenterRight - originRight).normalized;
            Vector2 actualRight = _bow.ResolveAimDirection(originRight, TestFeet, 1, crouching: false);
            Assert.Greater(actualRight.y, 0f, "Right-facing upward aim must point upward.");
            AssertVectorApprox(expectedRight, actualRight, 0.01f, "Right-facing upward aim must point at flying target center.");

            DestroyAndSync(rightTarget);

            // Facing -1: symmetric target at origin + (-4.5, 3.0) (~33.7 deg <= 50 deg)
            Vector2 originLeft = GetOrigin(TestFeet, -1, crouching: false);
            Vector2 targetCenterLeft = originLeft + new Vector2(-4.5f, 3.0f);
            CreateEnemyTarget("FlyingTargetLeft", targetCenterLeft, Vector2.zero, new Vector2(1f, 1f), out _);
            Physics2D.SyncTransforms();

            Vector2 expectedLeft = (targetCenterLeft - originLeft).normalized;
            Vector2 actualLeft = _bow.ResolveAimDirection(originLeft, TestFeet, -1, crouching: false);
            Assert.Less(actualLeft.x, 0f, "Left-facing upward aim must point left.");
            Assert.Greater(actualLeft.y, 0f, "Left-facing upward aim must point upward.");
            AssertVectorApprox(expectedLeft, actualLeft, 0.01f, "Left-facing upward aim must symmetrically aim at flying target center.");
        }

        [Test]
        public void ResolveAimDirection_HorizontalAndFlyingTargetsPresent_PrioritizesHorizontalStraight()
        {
            Vector2 origin = GetOrigin(TestFeet, 1, crouching: false);

            // Standing horizontal target spanning y=[0..2.0], intersecting [origin.y - 0.14, origin.y + 0.14]
            CreateEnemyTarget("HorizontalTarget", new Vector2(4.0f, 1.0f), Vector2.zero, new Vector2(1.0f, 2.0f), out _);
            // Closer valid flying target above
            CreateEnemyTarget("CloserFlyingTarget", origin + new Vector2(2.5f, 1.8f), Vector2.zero, new Vector2(0.8f, 0.8f), out _);
            Physics2D.SyncTransforms();

            Vector2 aimDir = _bow.ResolveAimDirection(origin, TestFeet, 1, crouching: false);
            AssertVectorApprox(Vector2.right, aimDir, 0.001f,
                "Horizontal target intersecting [origin.y - 0.14, origin.y + 0.14] must take priority over flying targets.");
        }

        [Test]
        public void ResolveAimDirection_LowAndFlyingTargetsPresent_PrioritizesLowTarget()
        {
            Vector2 origin = GetOrigin(TestFeet, 1, crouching: false);

            // Low target matching Enemy_Rat bounds: y=[0..0.70], center=(4.0, 0.35), max.y < origin.y - 0.14
            CreateEnemyTarget("LowTarget", new Vector2(4.0f, 0f), new Vector2(0f, 0.35f), new Vector2(1.0f, 0.7f), out _);
            // Closer valid flying target above (distSq ~9.49 < low target distSq ~10.75)
            CreateEnemyTarget("CloserFlyingTarget", origin + new Vector2(2.5f, 1.8f), Vector2.zero, new Vector2(0.8f, 0.8f), out _);
            Physics2D.SyncTransforms();

            Vector2 expectedLow = (new Vector2(4.0f, 0.35f) - origin).normalized;
            Vector2 aimDir = _bow.ResolveAimDirection(origin, TestFeet, 1, crouching: false);
            Assert.Less(aimDir.y, 0f, "Low ground target must take priority over flying target.");
            AssertVectorApprox(expectedLow, aimDir, 0.01f,
                "When both low target and flying target exist, bow must still aim downward at the low target.");
        }

        [Test]
        public void ResolveAimDirection_FlyingTargetAbove50DegOrCeilingBlockedOrCrouchingOrDead_ReturnsStraight()
        {
            Vector2 origin = GetOrigin(TestFeet, 1, crouching: false);

            // (a) Target steeper than 50 deg: (1.5, 4.0) => 69.4 deg
            GameObject steepTarget = CreateEnemyTarget("SteepTarget", origin + new Vector2(1.5f, 4.0f), Vector2.zero, new Vector2(1f, 1f), out _);
            Physics2D.SyncTransforms();
            AssertVectorApprox(Vector2.right, _bow.ResolveAimDirection(origin, TestFeet, 1, crouching: false), 0.001f,
                "Target at 69.4 deg (> 50 deg cap) must return horizontal straight.");
            DestroyAndSync(steepTarget);

            // (b) Solid Ground=6 wall obstructing line of sight
            GameObject occludedTarget = CreateEnemyTarget("OccludedTarget", origin + new Vector2(4.5f, 3.0f), Vector2.zero, new Vector2(1f, 1f), out _);
            GameObject wall = CreateBoxCollider("SolidWall", GroundLayer, origin + new Vector2(2.25f, 1.5f), new Vector2(0.6f, 2.0f));
            Physics2D.SyncTransforms();
            AssertVectorApprox(Vector2.right, _bow.ResolveAimDirection(origin, TestFeet, 1, crouching: false), 0.001f,
                "Flying target occluded by solid Ground=6 wall must return horizontal straight.");
            DestroyAndSync(wall);
            DestroyAndSync(occludedTarget);

            // (c) Crouching suppresses upward auto-aim
            Vector2 crouchOrigin = GetOrigin(TestFeet, 1, crouching: true);
            GameObject crouchTarget = CreateEnemyTarget("CrouchValidFlyingTarget", crouchOrigin + new Vector2(4.5f, 3.0f), Vector2.zero, new Vector2(1f, 1f), out _);
            Physics2D.SyncTransforms();
            AssertVectorApprox(Vector2.right, _bow.ResolveAimDirection(crouchOrigin, TestFeet, 1, crouching: true), 0.001f,
                "Crouching shot must always return horizontal straight even when a valid flying target is ahead.");
            DestroyAndSync(crouchTarget);

            // (d) Dead Health target is ignored
            GameObject deadTarget = CreateEnemyTarget("DeadFlyingTarget", origin + new Vector2(4.5f, 3.0f), Vector2.zero, new Vector2(1f, 1f), out Health deadHealth);
            deadHealth.TakeDamage(new DamageInfo(9999, 1, 0f, 0f, false, _root));
            Assert.IsFalse(deadHealth.IsAlive, "Precondition: target Health must be dead.");
            Physics2D.SyncTransforms();
            AssertVectorApprox(Vector2.right, _bow.ResolveAimDirection(origin, TestFeet, 1, crouching: false), 0.001f,
                "Dead flying target must be ignored and return horizontal straight.");
            DestroyAndSync(deadTarget);

            // (e) Target behind facing direction (both +1 and -1)
            GameObject behindRight = CreateEnemyTarget("BehindFacingRight", origin + new Vector2(-4.5f, 3.0f), Vector2.zero, new Vector2(1f, 1f), out _);
            Physics2D.SyncTransforms();
            AssertVectorApprox(Vector2.right, _bow.ResolveAimDirection(origin, TestFeet, 1, crouching: false), 0.001f,
                "Flying target behind right-facing player must return straight right.");
            DestroyAndSync(behindRight);

            Vector2 originLeft = GetOrigin(TestFeet, -1, crouching: false);
            GameObject behindLeft = CreateEnemyTarget("BehindFacingLeft", originLeft + new Vector2(4.5f, 3.0f), Vector2.zero, new Vector2(1f, 1f), out _);
            Physics2D.SyncTransforms();
            AssertVectorApprox(Vector2.left, _bow.ResolveAimDirection(originLeft, TestFeet, -1, crouching: false), 0.001f,
                "Flying target behind left-facing player must return straight left.");
            DestroyAndSync(behindLeft);

            // (f) Target above +6.0u ceiling (both fully above and tall collider overlapping box edge with center > +6.0u)
            GameObject aboveCeilingSmall = CreateEnemyTarget("AboveCeilingSmall", origin + new Vector2(8.0f, 6.8f), Vector2.zero, new Vector2(1f, 1f), out _);
            Physics2D.SyncTransforms();
            AssertVectorApprox(Vector2.right, _bow.ResolveAimDirection(origin, TestFeet, 1, crouching: false), 0.001f,
                "Flying target completely above +6.0u ceiling must return horizontal straight.");
            DestroyAndSync(aboveCeilingSmall);

            GameObject aboveCeilingTall = CreateEnemyTarget("AboveCeilingTall", origin + new Vector2(8.0f, 6.5f), Vector2.zero, new Vector2(1f, 2f), out _);
            Physics2D.SyncTransforms();
            AssertVectorApprox(Vector2.right, _bow.ResolveAimDirection(origin, TestFeet, 1, crouching: false), 0.001f,
                "Tall flying target whose center exceeds +6.0u ceiling must return horizontal straight.");
            DestroyAndSync(aboveCeilingTall);
        }

        [Test]
        public void ResolveAimDirection_MultipleFlyingTargets_SelectsNearestValidTarget()
        {
            Vector2 origin = GetOrigin(TestFeet, 1, crouching: false);
            Vector2 nearCenter = origin + new Vector2(3.5f, 2.5f);
            Vector2 farCenter = origin + new Vector2(7.0f, 3.0f);

            CreateEnemyTarget("FarFlyingTarget", farCenter, Vector2.zero, new Vector2(1f, 1f), out _);
            CreateEnemyTarget("NearFlyingTarget", nearCenter, Vector2.zero, new Vector2(1f, 1f), out _);
            Physics2D.SyncTransforms();

            Vector2 expected = (nearCenter - origin).normalized;
            Vector2 actual = _bow.ResolveAimDirection(origin, TestFeet, 1, crouching: false);
            AssertVectorApprox(expected, actual, 0.01f, "Upward auto-aim must select the nearest valid flying target.");
        }

        [Test]
        public void ResolveAimDirection_OneWayPlatformBetweenOriginAndFlyingTarget_StillAimsUpward()
        {
            Vector2 origin = GetOrigin(TestFeet, 1, crouching: false);
            Vector2 targetCenter = origin + new Vector2(4.5f, 3.0f);

            CreateEnemyTarget("FlyingTargetAbovePlatform", targetCenter, Vector2.zero, new Vector2(1f, 1f), out _);
            CreateBoxCollider("OneWayPlatform", OneWayLayer, origin + new Vector2(2.25f, 1.5f), new Vector2(3.0f, 0.25f));
            Physics2D.SyncTransforms();

            Vector2 expected = (targetCenter - origin).normalized;
            Vector2 actual = _bow.ResolveAimDirection(origin, TestFeet, 1, crouching: false);
            AssertVectorApprox(expected, actual, 0.01f,
                "OneWayPlatform (layer 9) must not obstruct upward bow line of sight.");
        }

        private Vector2 GetOrigin(Vector2 feet, int facing, bool crouching)
        {
            Vector2 offset = _bow.Data.GetMuzzleOffset(crouching);
            offset.x *= facing;
            return feet + offset;
        }

        private GameObject CreateEnemyTarget(string name, Vector2 position, Vector2 colliderOffset, Vector2 colliderSize, out Health health)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform);
            go.layer = EnemyLayer;
            go.transform.position = position;

            var col = go.AddComponent<BoxCollider2D>();
            col.offset = colliderOffset;
            col.size = colliderSize;

            health = go.AddComponent<Health>();
            health.RestoreFull();

            var hurtbox = go.AddComponent<Hurtbox>();
            SetPrivateField(hurtbox, "_health", health);
            return go;
        }

        private GameObject CreateBoxCollider(string name, int layer, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform);
            go.layer = layer;
            go.transform.position = position;
            var col = go.AddComponent<BoxCollider2D>();
            col.size = size;
            return go;
        }

        private static void DestroyAndSync(GameObject target)
        {
            if (target != null)
                Object.DestroyImmediate(target);
            Physics2D.SyncTransforms();
        }

        private static PlayerBow CreateBowHarness(Transform parent, Vector2 position, LayerMask enemyMask, LayerMask groundMask)
        {
            var bowData = AssetDatabase.LoadAssetAtPath<BowWeaponData>(BowDataPath);
            var arrowPrefab = AssetDatabase.LoadAssetAtPath<RecoverableArrow>(PlayerArrowPrefabPath);
            Assert.IsNotNull(bowData, $"Missing BowWeaponData at {BowDataPath}");
            Assert.IsNotNull(arrowPrefab, $"Missing RecoverableArrow prefab at {PlayerArrowPrefabPath}");

            var playerGo = new GameObject("BowHarness");
            playerGo.transform.SetParent(parent);
            playerGo.layer = PlayerLayer;
            playerGo.transform.position = position;

            var health = playerGo.AddComponent<Health>();
            health.RestoreFull();
            var stats = new PlayerRunStats(health);

            var bow = playerGo.AddComponent<PlayerBow>();
            SetPrivateField(bow, "_data", bowData);
            SetPrivateField(bow, "_arrowPrefab", arrowPrefab);
            bow.Initialize(enemyMask, groundMask, stats);
            return bow;
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            var field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Missing private field {target.GetType().Name}.{fieldName}");
            field.SetValue(target, value);
        }

        private static void AssertVectorApprox(Vector2 expected, Vector2 actual, float tolerance, string message)
        {
            Assert.AreEqual(expected.x, actual.x, tolerance, $"{message} (X mismatch: expected {expected}, got {actual})");
            Assert.AreEqual(expected.y, actual.y, tolerance, $"{message} (Y mismatch: expected {expected}, got {actual})");
        }
    }
}
