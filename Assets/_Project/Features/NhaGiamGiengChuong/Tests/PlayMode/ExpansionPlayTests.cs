using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DeadCells.Combat;
using DeadCells.Currency;
using DeadCells.Enemies;
using DeadCells.HUD;
using DeadCells.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace DeadCells.NhaGiamGiengChuong.Tests.Play
{
    public sealed class ExpansionPlayTests : InputTestFixture
    {
        public override void TearDown()
        {
            Time.timeScale = 1f;
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator P08_SwitchDoorTeleportGateLoreTabletGoldDropAndSecondarySewerExitWinFlow()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            yield return PlayModeTestHelper.LoadLevelScene();

            var run = Object.FindAnyObjectByType<LevelRunController>();
            var player = Object.FindAnyObjectByType<PlayerController>();
            var wallet = Object.FindAnyObjectByType<GoldWallet>();
            var panel = Object.FindAnyObjectByType<ResultPanel>();
            var lore = Object.FindObjectsByType<LoreTablet>(FindObjectsInactive.Include).Single(t => t.name == "I16_LoreTablet");
            var sewerExit = Object.FindObjectsByType<SecondaryBiomeExitTrigger>(FindObjectsInactive.Include).Single(e => e.name == "I15_SewerExitTrigger");
            var switchDoors = Object.FindObjectsByType<SwitchDoor>();
            var tpGates = Object.FindObjectsByType<TeleportGate>();

            yield return PlayModeTestHelper.WaitForPlaying(run);

            // 1. Teleport discovery gating at start: TP_0_Spawn cannot warp to undiscovered TP_1_EastVault
            var tp0 = tpGates.Single(t => t.name == "TP_0_Spawn");
            var tp1 = tpGates.Single(t => t.name == "TP_1_EastVault");
            PlayModeTestHelper.PositionPlayerAtFeet(player, new Vector2(15.5f, 0f));
            yield return new WaitForFixedUpdate();
            yield return null;
            Assert.IsTrue(tp0.IsDiscovered);
            Assert.IsFalse(tp1.IsDiscovered);
            Assert.IsFalse(tp0.TryTeleport(), "[P08/UndiscoveredReject] TP_0 must not warp to undiscovered TP_1.");
            var scanner = new MinimapWorldScanner(0.5f);
            var markers = new List<MinimapMarker>();
            scanner.ScanStaticLandmarks();
            scanner.CollectMarkers(player, markers, 1f);
            Assert.AreEqual(2, markers.Count(marker => marker.Kind == MinimapMarkerKind.TeleportLocked));
            Assert.AreEqual(4, markers.Count(marker => marker.Kind == MinimapMarkerKind.TeleportUnvisited));
            Assert.IsFalse(markers.Any(marker => marker.Kind == MinimapMarkerKind.Teleport));
            AssertPortalMarker(tp0, MinimapMarkerKind.TeleportLocked);
            AssertPortalMarker(tp1, MinimapMarkerKind.TeleportUnvisited);
            Assert.AreEqual(3, markers.Count(marker => marker.Kind == MinimapMarkerKind.ExitLocked));
            Assert.IsFalse(markers.Any(marker => marker.Kind == MinimapMarkerKind.Exit));

            void AssertPortalMarker(TeleportGate gate, MinimapMarkerKind kind)
            {
                var marker = markers.Single(candidate => candidate.WorldPosition == (Vector2)gate.transform.position
                    && candidate.Kind is MinimapMarkerKind.Teleport or MinimapMarkerKind.TeleportLocked or MinimapMarkerKind.TeleportUnvisited);
                Assert.AreEqual(kind, marker.Kind, gate.GateId);
            }

            // 1b. Room N treasure cache keeps its 4 coins resting at the authored height until the player comes close
            var staticCache = Object.FindObjectsByType<GoldPickup>(FindObjectsInactive.Include)
                .Where(c => c.name.StartsWith("GoldCache_N_", System.StringComparison.Ordinal))
                .ToArray();
            Assert.AreEqual(4, staticCache.Length, "[P08/StaticGoldCache] Room N must hold 4 statically placed GoldPickup coins.");
            foreach (var coin in staticCache)
            {
                Assert.AreEqual(8.45f, coin.transform.position.y, 0.05f, $"[P08/StaticGoldRest/{coin.name}] Static coin must rest at authored y=8.45.");
                Assert.AreEqual("VFX", coin.GetComponentInChildren<SpriteRenderer>(true).sortingLayerName, $"[P08/StaticGoldVfx/{coin.name}]");
            }

            // 2. Wake Zone M1, defeat Grenadier_M1 -> verifies LootPickup drops on VFX sorting layer & credits GoldWallet
            int goldBefore = wallet.Balance;
            PlayModeTestHelper.PositionPlayerAtFeet(player, new Vector2(82f, 0f));
            yield return new WaitForFixedUpdate();
            yield return null;
            var grenadierM1 = Object.FindObjectsByType<EnemyController>().Single(e => e.name == "Enemy_Grenadier_M1");
            Assert.IsTrue(grenadierM1.enabled, "[P08/ZoneM1] Enemy_Grenadier_M1 must wake in Zone M1.");
            Assert.IsTrue(grenadierM1.GetComponent<Health>().TakeDamage(new DamageInfo(9999, 1, 0f, 0f, false, player.gameObject)));
            yield return null;
            var coinProbe = new Vector2(92f, 3.5f);
            var droppedCoin = Object.FindObjectsByType<LootPickup>(FindObjectsInactive.Exclude)
                .OrderBy(c => Vector2.Distance(c.transform.position, coinProbe))
                .FirstOrDefault();
            Assert.IsNotNull(droppedCoin, "[P08/GoldDrop] Defeating enemy must spawn LootPickup via LootDropper.");
            Assert.LessOrEqual(Vector2.Distance(droppedCoin.transform.position, coinProbe), 3.0f,
                $"[P08/GoldDropNear] Nearest LootPickup '{droppedCoin.name}' at {droppedCoin.transform.position} must spawn near Enemy_Grenadier_M1 (92, 3.5).");
            Assert.AreEqual("VFX", droppedCoin.GetComponent<SpriteRenderer>().sortingLayerName, "[P08/CoinVfxLayer]");
            PlayModeTestHelper.PositionPlayerAtFeet(player, new Vector2(92f, 3.5f));
            yield return PlayModeTestHelper.WaitUntil(() => wallet.Balance > goldBefore, 2.5f, "[P08/GoldCollected] LootPickup must credit GoldWallet.");
            Assert.Greater(wallet.Balance, goldBefore);

            // 3. Open SwitchDoor SD_1_EastVault at (144, 0): collider unlocks immediately, animation plays & lifts barrier, then completes
            var sd1 = switchDoors.Single(d => d.name == "SD_1_EastVault");
            float barrierStartY = sd1.DoorBarrierRoot.transform.position.y;
            PlayModeTestHelper.PositionPlayerAtFeet(player, new Vector2(144f, 0f));
            yield return new WaitForFixedUpdate();
            yield return null;
            Assert.IsTrue(sd1.TryInteract(), "[P08/OpenSD1]");
            Assert.IsTrue(sd1.IsAnimatingOpen, "[P08/OpenSD1Animating] Opening animation coroutine must start in PlayMode.");
            Assert.IsTrue(sd1.DoorBarrierRoot.GetComponentsInChildren<Collider2D>(true).All(c => !c.enabled),
                "[P08/OpenSD1ColliderImmediate] Barrier colliders must disable immediately on frame 0.");
            yield return PlayModeTestHelper.WaitUntil(
                () => !sd1.DoorBarrierRoot.activeInHierarchy || sd1.DoorBarrierRoot.transform.position.y > barrierStartY + 0.25f,
                1.0f,
                "[P08/OpenSD1BarrierLifts] Door barrier must visibly retract upward during opening animation.");
            yield return PlayModeTestHelper.WaitUntil(() => !sd1.IsAnimatingOpen && !sd1.DoorBarrierRoot.activeInHierarchy, 1.5f,
                "[P08/OpenSD1AnimComplete] Animated door retraction must complete and deactivate barrier.");

            PlayModeTestHelper.PositionPlayerAtFeet(player, new Vector2(161f, 0f));
            yield return new WaitForFixedUpdate();
            yield return null;
            Assert.IsTrue(tp1.IsDiscovered, "[P08/DiscoverTP1]");
            scanner.CollectMarkers(player, markers, 1f);
            AssertPortalMarker(tp0, MinimapMarkerKind.Teleport);
            AssertPortalMarker(tp1, MinimapMarkerKind.Teleport);
            Assert.AreEqual(1, markers.Count(marker => marker.Kind == MinimapMarkerKind.TeleportLocked));
            Assert.AreEqual(3, markers.Count(marker => marker.Kind == MinimapMarkerKind.TeleportUnvisited));
            Assert.IsTrue(tp1.TryTeleport(), "[P08/TeleportTP1ToTP0]");
            Assert.AreEqual(15.5f, PlayModeTestHelper.GetPlayerFeet(player).x, 0.25f);

            // 4. Inspect LoreTablet I16 in Room S at (72, 24) and auto-close on walk away
            PlayModeTestHelper.PositionPlayerAtFeet(player, new Vector2(72f, 24f));
            yield return new WaitForFixedUpdate();
            yield return null;
            Assert.IsTrue(lore.TryInteract(), "[P08/LoreOpen]");
            Assert.IsTrue(lore.IsReading);
            PlayModeTestHelper.PositionPlayerAtFeet(player, new Vector2(50f, 24f));
            yield return new WaitForFixedUpdate();
            yield return null;
            Assert.IsFalse(lore.IsReading, "[P08/LoreAutoClose]");

            // 5. Toxic Sewers secondary exit in Room P: wake P1, kill Shield_P1 + Archer_P1, open SD_2_SewerExit, trigger win at (224, -15)
            PlayModeTestHelper.PositionPlayerAtFeet(player, new Vector2(180f, -16f));
            yield return new WaitForFixedUpdate();
            yield return null;
            var enemies = Object.FindObjectsByType<EnemyController>();
            Assert.IsTrue(
                enemies.Single(e => e.name == "Enemy_Shield_P1").GetComponent<Health>()
                    .TakeDamage(new DamageInfo(9999, 0, 0f, 0.5f, false, player.gameObject)),
                "[P08/KillShieldP1] Directionless + stun damage must bypass front shield block.");
            Assert.IsTrue(
                enemies.Single(e => e.name == "Enemy_Archer_P1").GetComponent<Health>()
                    .TakeDamage(new DamageInfo(9999, 1, 0f, 0f, false, player.gameObject)),
                "[P08/KillArcherP1]");
            yield return null;

            var sd2 = switchDoors.Single(d => d.name == "SD_2_SewerExit");
            PlayModeTestHelper.PositionPlayerAtFeet(player, new Vector2(206f, -16f));
            yield return new WaitForFixedUpdate();
            yield return null;
            Assert.IsTrue(sd2.TryInteract(), "[P08/OpenSD2]");
            Assert.IsTrue(sewerExit.IsUnlocked, "[P08/SewerExitUnlocked]");
            scanner.CollectMarkers(player, markers, 1f);
            Assert.AreEqual(2, markers.Count(marker => marker.Kind == MinimapMarkerKind.ExitLocked));
            var openExit = markers.Single(marker => marker.Kind == MinimapMarkerKind.Exit);
            Assert.AreEqual((Vector2)sewerExit.transform.position, openExit.WorldPosition);

            // Stand in front of unlocked Sewer exit: must show [E] prompt, NOT auto-win on touch, and win via real Keyboard [E] press
            PlayModeTestHelper.PositionPlayerAtFeet(player, new Vector2(224f, -16f));
            yield return new WaitForFixedUpdate();
            yield return null;
            Assert.IsFalse(run.IsEnded, "[P08/SewerNoAutoTouchWin] Standing on unlocked Sewer exit must wait for [E].");
            Assert.IsTrue(sewerExit.PromptVisible, "[P08/SewerPromptVisible] Unlocked Sewer exit must show [E] prompt.");

            Press(keyboard.eKey);
            yield return null;
            Release(keyboard.eKey);
            yield return PlayModeTestHelper.WaitUntil(() => run.IsEnded && panel.IsVisible, 2f, "[P08/SewerWinSettle]");
            Assert.AreEqual(LevelOutcome.Win, run.Outcome);
            Assert.AreEqual(ResultPanel.WinTitle, panel.TitleText.text);
        }
    }
}
