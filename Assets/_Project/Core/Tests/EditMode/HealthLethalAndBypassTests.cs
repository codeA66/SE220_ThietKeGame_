using System.Collections.Generic;
using DeadCells.Combat;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadCells.Core.Tests
{
    public sealed class HealthLethalAndBypassTests
    {
        private GameObject _root;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("__HealthLethalAndBypassTestRoot");
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null)
            {
                Object.DestroyImmediate(_root);
                _root = null;
            }
        }

        [Test]
        public void TakeDamage_WhenLethalInterceptorReturnsTrue_ClampsToOneAndSuppressesDied()
        {
            var health = _root.AddComponent<Health>();
            health.Initialize(100, 0f);

            int diedCount = 0;
            int damagedCount = 0;
            int changedCount = 0;
            int lastCurrent = -1;
            int lastMax = -1;
            int interceptorCalls = 0;
            var eventOrder = new List<string>();

            health.Died += _ =>
            {
                diedCount++;
                eventOrder.Add("Died");
            };
            health.Damaged += _ =>
            {
                damagedCount++;
                eventOrder.Add("Damaged");
            };
            health.Changed += (cur, max) =>
            {
                changedCount++;
                lastCurrent = cur;
                lastMax = max;
                eventOrder.Add("Changed");
            };
            health.LethalInterceptor = _ =>
            {
                interceptorCalls++;
                return true;
            };

            // Non-lethal hit must not invoke LethalInterceptor.
            Assert.IsTrue(health.TakeDamage(new DamageInfo(40, 1, 0f, 0f, false, _root)));
            Assert.AreEqual(60, health.Current);
            Assert.AreEqual(0, interceptorCalls);
            Assert.AreEqual(1, damagedCount);
            Assert.AreEqual(0, diedCount);

            eventOrder.Clear();

            // First lethal hit clamps to 1, fires Changed then Damaged, and suppresses Died.
            Assert.IsTrue(health.TakeDamage(new DamageInfo(150, 1, 0f, 0f, false, _root)));
            Assert.AreEqual(1, health.Current);
            Assert.IsTrue(health.IsAlive);
            Assert.AreEqual(1, lastCurrent);
            Assert.AreEqual(100, lastMax);
            Assert.AreEqual(2, changedCount);
            Assert.AreEqual(2, damagedCount);
            Assert.AreEqual(0, diedCount);
            Assert.AreEqual(1, interceptorCalls);
            CollectionAssert.AreEqual(new[] { "Changed", "Damaged" }, eventOrder);

            // Duplicate lethal hit while clamped at 1 stays clamped at 1 and still suppresses Died.
            Assert.IsTrue(health.TakeDamage(new DamageInfo(999, 1, 0f, 0f, true, _root)));
            Assert.AreEqual(1, health.Current);
            Assert.IsTrue(health.IsAlive);
            Assert.AreEqual(1, lastCurrent);
            Assert.AreEqual(3, changedCount);
            Assert.AreEqual(3, damagedCount);
            Assert.AreEqual(0, diedCount);
            Assert.AreEqual(2, interceptorCalls);
        }

        [Test]
        public void TakeDamage_WhenLethalInterceptorReturnsTrue_AppliesInvulnerabilityWindow()
        {
            var health = _root.AddComponent<Health>();
            health.Initialize(100, 5f);
            health.LethalInterceptor = _ => true;

            Assert.IsTrue(health.TakeDamage(new DamageInfo(150, 1, 0f, 0f, false, _root)));
            Assert.AreEqual(1, health.Current);
            Assert.IsTrue(health.IsInvulnerable);
            Assert.IsFalse(health.TakeDamage(new DamageInfo(50, 1, 0f, 0f, false, _root)));
        }

        [Test]
        public void TakeDamage_WhenLethalInterceptorReturnsFalse_KillsAndFiresDied()
        {
            var health = _root.AddComponent<Health>();
            health.Initialize(100, 0f);

            int diedCount = 0;
            int damagedCount = 0;
            int interceptorCalls = 0;
            int lastCurrent = -1;
            int lastMax = -1;

            health.Died += _ => diedCount++;
            health.Damaged += _ => damagedCount++;
            health.Changed += (cur, max) =>
            {
                lastCurrent = cur;
                lastMax = max;
            };
            health.LethalInterceptor = _ =>
            {
                interceptorCalls++;
                return false;
            };

            Assert.IsTrue(health.TakeDamage(new DamageInfo(100, 1, 0f, 0f, false, _root)));
            Assert.AreEqual(0, health.Current);
            Assert.IsFalse(health.IsAlive);
            Assert.AreEqual(0, lastCurrent);
            Assert.AreEqual(100, lastMax);
            Assert.AreEqual(1, interceptorCalls);
            Assert.AreEqual(0, damagedCount);
            Assert.AreEqual(1, diedCount);
        }

        [Test]
        public void TakeDamage_BypassFlags_PierceInvulnerabilityAndDamageFilterOnlyWhenTrue()
        {
            var defaultHit = new DamageInfo(10, 1, 0f, 0f, false, _root);
            Assert.IsFalse(defaultHit.BypassDamageFilter);
            Assert.IsFalse(defaultHit.BypassInvulnerability);

            var health = _root.AddComponent<Health>();
            health.Initialize(100, 10f); // Time.time == 0 in EditMode -> invulnerable until 10f after hit
            bool allowFilteredHit = false;
            health.DamageFilter = _ => allowFilteredHit;

            int blockedCount = 0;
            int damagedCount = 0;
            int diedCount = 0;
            health.Blocked += _ => blockedCount++;
            health.Damaged += _ => damagedCount++;
            health.Died += _ => diedCount++;

            // Default flags preserve DamageFilter and raise Blocked.
            Assert.IsFalse(health.TakeDamage(defaultHit));
            Assert.AreEqual(1, blockedCount);
            Assert.AreEqual(100, health.Current);
            Assert.IsFalse(health.IsInvulnerable);

            // bypassDamageFilter: true pierces DamageFilter only and starts invulnerability window.
            Assert.IsTrue(health.TakeDamage(new DamageInfo(10, 1, 0f, 0f, false, _root,
                bypassDamageFilter: true, bypassInvulnerability: false)));
            Assert.AreEqual(90, health.Current);
            Assert.AreEqual(1, damagedCount);
            Assert.IsTrue(health.IsInvulnerable);

            // While invulnerable, default hit fails at step 2 before invoking DamageFilter/Blocked.
            Assert.IsFalse(health.TakeDamage(defaultHit));
            Assert.AreEqual(1, blockedCount);
            Assert.AreEqual(90, health.Current);

            // bypassDamageFilter: true alone cannot pierce invulnerability.
            Assert.IsFalse(health.TakeDamage(new DamageInfo(10, 1, 0f, 0f, false, _root,
                bypassDamageFilter: true, bypassInvulnerability: false)));
            Assert.AreEqual(90, health.Current);

            // bypassInvulnerability: true alone pierces invulnerability but still respects DamageFilter.
            Assert.IsFalse(health.TakeDamage(new DamageInfo(10, 1, 0f, 0f, false, _root,
                bypassDamageFilter: false, bypassInvulnerability: true)));
            Assert.AreEqual(2, blockedCount);
            Assert.AreEqual(90, health.Current);

            // When DamageFilter allows the hit, bypassInvulnerability: true pierces invulnerability.
            allowFilteredHit = true;
            Assert.IsTrue(health.TakeDamage(new DamageInfo(10, 1, 0f, 0f, false, _root,
                bypassDamageFilter: false, bypassInvulnerability: true)));
            Assert.AreEqual(80, health.Current);
            Assert.AreEqual(2, damagedCount);
            Assert.IsTrue(health.IsInvulnerable);

            // Both bypass flags true pierce both invulnerability and DamageFilter.
            allowFilteredHit = false;
            Assert.IsTrue(health.TakeDamage(new DamageInfo(80, 1, 0f, 0f, false, _root,
                bypassDamageFilter: true, bypassInvulnerability: true)));
            Assert.AreEqual(0, health.Current);
            Assert.IsFalse(health.IsAlive);
            Assert.AreEqual(1, diedCount);
            Assert.AreEqual(2, blockedCount);
        }

        [Test]
        public void TakeDamage_ZeroInvulnerabilityAfterHit_AllowsConsecutiveHitsAtSameTime()
        {
            var health = _root.AddComponent<Health>();
            health.Initialize(100, 0f);

            int damagedCount = 0;
            int changedCount = 0;
            int diedCount = 0;
            health.Damaged += _ => damagedCount++;
            health.Changed += (_, _) => changedCount++;
            health.Died += _ => diedCount++;

            Assert.IsTrue(health.TakeDamage(new DamageInfo(30, 1, 0f, 0f, false, _root)));
            Assert.AreEqual(70, health.Current);
            Assert.IsFalse(health.IsInvulnerable);

            Assert.IsTrue(health.TakeDamage(new DamageInfo(30, 1, 0f, 0f, false, _root)));
            Assert.AreEqual(40, health.Current);
            Assert.IsFalse(health.IsInvulnerable);

            Assert.IsTrue(health.TakeDamage(new DamageInfo(40, 1, 0f, 0f, false, _root)));
            Assert.AreEqual(0, health.Current);
            Assert.IsFalse(health.IsAlive);
            Assert.AreEqual(2, damagedCount);
            Assert.AreEqual(3, changedCount);
            Assert.AreEqual(1, diedCount);
        }

        [Test]
        public void TakeDamage_ZeroOrNegativeDamageOrAlreadyDead_ReturnsFalseEvenWithBypass()
        {
            var health = _root.AddComponent<Health>();
            health.Initialize(100, 0f);

            int changedCount = 0;
            int damagedCount = 0;
            int diedCount = 0;
            int blockedCount = 0;
            int filterCalls = 0;
            int interceptorCalls = 0;

            health.Changed += (_, _) => changedCount++;
            health.Damaged += _ => damagedCount++;
            health.Died += _ => diedCount++;
            health.Blocked += _ => blockedCount++;
            health.DamageFilter = _ =>
            {
                filterCalls++;
                return false;
            };
            health.LethalInterceptor = _ =>
            {
                interceptorCalls++;
                return true;
            };

            // Zero damage returns false without firing events or hooks even when both bypasses are true.
            Assert.IsFalse(health.TakeDamage(new DamageInfo(0, 1, 0f, 0f, false, _root,
                bypassDamageFilter: true, bypassInvulnerability: true)));
            Assert.AreEqual(100, health.Current);

            // Negative damage returns false without firing events or hooks even when both bypasses are true.
            Assert.IsFalse(health.TakeDamage(new DamageInfo(-25, 1, 0f, 0f, false, _root,
                bypassDamageFilter: true, bypassInvulnerability: true)));
            Assert.AreEqual(100, health.Current);
            Assert.AreEqual(0, changedCount);
            Assert.AreEqual(0, damagedCount);
            Assert.AreEqual(0, diedCount);
            Assert.AreEqual(0, blockedCount);
            Assert.AreEqual(0, filterCalls);
            Assert.AreEqual(0, interceptorCalls);

            // Kill health cleanly, then confirm any follow-up bypass hit returns false with zero events.
            health.LethalInterceptor = null;
            Assert.IsTrue(health.TakeDamage(new DamageInfo(100, 1, 0f, 0f, false, _root,
                bypassDamageFilter: true, bypassInvulnerability: true)));
            Assert.AreEqual(0, health.Current);
            Assert.IsFalse(health.IsAlive);
            Assert.AreEqual(1, changedCount);
            Assert.AreEqual(0, damagedCount);
            Assert.AreEqual(1, diedCount);

            health.LethalInterceptor = _ =>
            {
                interceptorCalls++;
                return true;
            };
            Assert.IsFalse(health.TakeDamage(new DamageInfo(50, 1, 0f, 0f, false, _root,
                bypassDamageFilter: true, bypassInvulnerability: true)));
            Assert.AreEqual(0, health.Current);
            Assert.AreEqual(1, changedCount);
            Assert.AreEqual(0, damagedCount);
            Assert.AreEqual(1, diedCount);
            Assert.AreEqual(0, blockedCount);
            Assert.AreEqual(0, filterCalls);
            Assert.AreEqual(0, interceptorCalls);
        }
    }
}
