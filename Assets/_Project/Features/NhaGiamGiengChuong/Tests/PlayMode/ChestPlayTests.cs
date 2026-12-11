using System.Collections;
using System.Linq;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Enemies;
using DeadCells.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeadCells.NhaGiamGiengChuong.Tests.Play
{
    public sealed class ChestPlayTests : InputTestFixture
    {
        private Keyboard _keyboard;
        private Gamepad _gamepad;

        public override void Setup()
        {
            base.Setup();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _gamepad = InputSystem.AddDevice<Gamepad>();
        }

        public override void TearDown()
        {
            Time.timeScale = 1f;
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator P03_HealingChestI3_WorksViaRealKeyboardAndGamepadInputWithRatAlive()
        {
            // Variant 1: Keyboard E key
            yield return RunChestInputVariant("KeyboardE", useGamepad: false);

            // Variant 2: Gamepad buttonNorth
            yield return RunChestInputVariant("GamepadButtonNorth", useGamepad: true);
        }

        private IEnumerator RunChestInputVariant(string label, bool useGamepad)
        {
            yield return PlayModeTestHelper.LoadLevelScene();

            var run = UnityEngine.Object.FindAnyObjectByType<LevelRunController>();
            var player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            var chest = UnityEngine.Object.FindAnyObjectByType<HealingChest>();
            var ratG = UnityEngine.Object.FindObjectsByType<EnemyController>()
                .Single(e => e.name == "Enemy_Rat_G");
            Assert.IsNotNull(chest, $"[P03/{label}] Missing I3 HealingChest.");
            Assert.AreEqual(25, chest.PaidHealGoldCost);

            yield return PlayModeTestHelper.WaitForPlaying(run);

            // Confirm Rat G is alive throughout
            Assert.IsTrue(ratG.GetComponent<Health>().IsAlive, $"[P03/{label}] Rat G must be alive.");

            // 1. Outside trigger zone: press Interact -> no effect
            PlayModeTestHelper.PositionPlayerAtFeet(player, new Vector2(66f, 0f));
            yield return new WaitForFixedUpdate();
            yield return TapInteract(useGamepad);
            Assert.IsTrue(chest.HasReward, $"[P03/{label}/Outside] Reward untouched.");
            Assert.AreEqual(string.Empty, chest.LastFeedbackMessage);

            // 2. Inside trigger at full flasks: press Interact -> "Bình máu đã đầy", reward preserved
            PlayModeTestHelper.PositionPlayerAtFeet(player, new Vector2(72f, 0f));
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(player.Flasks.MaxFlasks, player.Flasks.CurrentFlasks);

            string feedback = null;
            int heals = 0;
            chest.FeedbackShown += m => feedback = m;
            chest.Healed += () => heals++;

            yield return TapInteract(useGamepad);
            Assert.AreEqual(HealingChest.FullFlasksMessage, feedback, $"[P03/{label}/FullFlasks] Expected 'Bình máu đã đầy'.");
            Assert.IsTrue(chest.HasReward, $"[P03/{label}/FullFlasks] Reward must remain.");
            Assert.AreEqual(0, heals);

            // 3. Drink 1 flask inside trigger -> prompt appears; press Interact -> refills flasks to Max, prompt & glow off
            Assert.IsTrue(player.Health.TakeDamage(new DamageInfo(35, 1, 0f, 0f, false, null)));
            Assert.IsTrue(player.Flasks.TryStartDrink(false));
            Assert.IsTrue(player.Flasks.TickDrink(PlayerFlaskInventory.DrinkDurationSeconds));
            Assert.AreEqual(1, player.Flasks.CurrentFlasks);
            yield return null;
            Assert.IsTrue(chest.PromptVisible, $"[P03/{label}/MissingFlask] Prompt must be visible.");

            yield return TapInteract(useGamepad);
            Assert.AreEqual(player.Flasks.MaxFlasks, player.Flasks.CurrentFlasks, $"[P03/{label}/Refilled] Must restore to Max flasks.");
            Assert.AreEqual(1, heals, $"[P03/{label}/Refilled] Refill count expected=1.");
            Assert.IsTrue(chest.IsConsumed);
            Assert.IsFalse(chest.PromptVisible);
            Assert.IsFalse(chest.GlowVisible);
            Assert.IsTrue(ratG.GetComponent<Health>().IsAlive, $"[P03/{label}/RatAlive] Rat still alive.");

            // 4. The paid option is visible after free stock runs out, but needs sufficient gold.
            Wallet.Reset();
            yield return new WaitForSeconds(0.6f);
            Assert.IsTrue(player.Health.TakeDamage(new DamageInfo(25, 1, 0f, 0f, false, null)));
            Assert.IsTrue(player.Flasks.TryStartDrink(false));
            Assert.IsTrue(player.Flasks.TickDrink(PlayerFlaskInventory.DrinkDurationSeconds));
            int expectedRemainingFlasks = player.Flasks.CurrentFlasks;
            Assert.Less(expectedRemainingFlasks, player.Flasks.MaxFlasks);

            yield return TapInteract(useGamepad);
            Assert.AreEqual(expectedRemainingFlasks, player.Flasks.CurrentFlasks, $"[P03/{label}/SecondSpend] Must stay spent.");
            Assert.AreEqual(1, heals);
            var prompt = chest.PromptIndicator.GetComponentInChildren<Text>(true);
            Assert.IsTrue(chest.PromptVisible);
            Assert.AreEqual("Cần 25 vàng", prompt.text);

            Wallet.AddGold(chest.PaidHealGoldCost);
            yield return null;
            Assert.AreEqual("[E] Hồi bình máu · 25 vàng", prompt.text);
            yield return TapInteract(useGamepad);
            Assert.AreEqual(player.Flasks.MaxFlasks, player.Flasks.CurrentFlasks);
            Assert.AreEqual(2, heals);
            Assert.AreEqual(0, Wallet.Gold);
            Assert.IsFalse(chest.HasPaidHeal);
            Assert.IsFalse(chest.GlowVisible);
        }

        private IEnumerator TapInteract(bool useGamepad)
        {
            // Ensure we are on DynamicUpdate before injecting InputSystem events
            yield return null;
            if (useGamepad)
            {
                Press(_gamepad.buttonNorth);
                yield return null;
                Release(_gamepad.buttonNorth);
                yield return null;
            }
            else
            {
                Press(_keyboard.eKey);
                yield return null;
                Release(_keyboard.eKey);
                yield return null;
            }
        }
    }
}
