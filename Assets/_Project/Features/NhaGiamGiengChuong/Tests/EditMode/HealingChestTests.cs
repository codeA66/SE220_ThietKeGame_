using System;
using System.Collections.Generic;
using System.Reflection;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Core.StateMachine;
using DeadCells.Enemies;
using DeadCells.Player;
using DeadCells.Player.StateMachine;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DeadCells.NhaGiamGiengChuong.Tests.Unit
{
    public sealed class HealingChestTests
    {
        private const string PlayerPrefabPath = "Assets/_Project/Features/Player/Prefabs/Player.prefab";
        private readonly List<GameObject> _created = new();
        private readonly List<Sprite> _createdSprites = new();
        private string _previousScene;

        private sealed class DummyPlayState : IPlayerState
        {
            public void Enter() { }
            public void Exit() { }
            public void Tick() { }
            public void FixedTick() { }
        }

        private sealed class CallbackCoreState : IState
        {
            private readonly Action _onTick;
            public CallbackCoreState(Action onTick) => _onTick = onTick;
            public void Enter() { }
            public void Exit() { }
            public void Tick() => _onTick?.Invoke();
            public void FixedTick() { }
        }

        private sealed class CallbackPlayerState : IPlayerState
        {
            private readonly Action _onTick;
            public CallbackPlayerState(Action onTick) => _onTick = onTick;
            public void Enter() { }
            public void Exit() { }
            public void Tick() => _onTick?.Invoke();
            public void FixedTick() { }
        }

        [SetUp]
        public void SetUp()
        {
            Wallet.Reset();
            _previousScene = Assets.GeometryAuditHelper.CaptureCurrentScenePath();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                    Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
            foreach (var sprite in _createdSprites)
                Object.DestroyImmediate(sprite);
            _createdSprites.Clear();
            DamagePopup.ClearPoolForTests();
            foreach (var popup in Object.FindObjectsByType<DamagePopup>(FindObjectsInactive.Include))
            {
                if (popup != null)
                    Object.DestroyImmediate(popup.gameObject);
            }
            Time.timeScale = 1f;
            Wallet.Reset();
            Assets.GeometryAuditHelper.RestoreScene(_previousScene);
        }

        [Test]
        public void U04_HealingChest_RefillsFlasksOnce_DisablesPromptAndGlow_AndIgnoresRepeatOrSecondSpend()
        {
            var f = CreateFixture();
            Assert.AreEqual(0, f.Chest.PaidHealGoldCost);

            // Negative control: taking HP damage while flasks are full keeps prompt hidden and preserves reward.
            Assert.IsTrue(f.Health.TakeDamage(new DamageInfo(35, 1, 0f, 0f, false, null)));
            Assert.AreEqual(65, f.Health.Current);
            f.Chest.RefreshVisualState();
            Assert.IsFalse(f.Chest.PromptVisible, "[U04/FullFlasksDamagedHP] prompt must stay hidden when flasks are full.");
            Assert.IsFalse(f.Chest.TryInteract(), "[U04/FullFlasksDamagedHP] expected=false");
            Assert.AreEqual(HealingChest.FullFlasksMessage, f.Chest.LastFeedbackMessage);
            Assert.IsTrue(f.Chest.HasReward);

            // Drink 1 flask so CurrentFlasks drops to 1/2 -> chest prompt appears.
            Assert.IsTrue(f.Flasks.TryStartDrink(false));
            Assert.IsTrue(f.Flasks.TickDrink(PlayerFlaskInventory.DrinkDurationSeconds));
            Assert.AreEqual(1, f.Flasks.CurrentFlasks);

            int healEvents = 0;
            f.Chest.Healed += () => healEvents++;
            f.Chest.RefreshVisualState();
            Assert.IsTrue(f.Chest.PromptVisible, "[U04/Before] prompt should be visible when missing flask charges.");
            Assert.IsTrue(f.Chest.GlowVisible, "[U04/Before] glow should be visible.");

            // First press refills flasks to Max, consumes reward, turns off prompt and glow.
            Assert.IsTrue(f.Chest.TryInteract(), "[U04/FirstPress] expected=true");
            Assert.AreEqual(f.Flasks.MaxFlasks, f.Flasks.CurrentFlasks, "[U04/FirstPress] Flasks expected=Max");
            Assert.AreEqual(1, healEvents, "[U04/FirstPress] healEvents expected=1");
            Assert.IsTrue(f.Chest.IsConsumed);
            Assert.IsFalse(f.Chest.HasPaidHeal);
            Assert.IsFalse(f.Chest.PromptVisible);
            Assert.IsFalse(f.Chest.GlowVisible);
            Assert.IsFalse(f.PromptGo.activeSelf);
            Assert.IsFalse(f.GlowGo.activeSelf);

            // Repeat interact ignored.
            Assert.IsFalse(f.Chest.TryInteract(), "[U04/RepeatPress] expected=false");
            Assert.AreEqual(1, healEvents);

            // Spend another flask later in same run: chest stays consumed, flasks remain at 1.
            SpendOneFlask(f.Health, f.Flasks, 40);
            Assert.AreEqual(1, f.Flasks.CurrentFlasks);
            Assert.IsFalse(f.Chest.TryInteract(), "[U04/AfterSecondSpend] expected=false");
            Assert.AreEqual(1, f.Flasks.CurrentFlasks, "[U04/AfterSecondSpend] Flasks expected=1");
            Assert.AreEqual(1, healEvents);
        }

        [TestCase(1)]
        [TestCase(2)]
        public void PaidHeal_UnlocksAfterFreeStock_AndDebitsOnePurchaseDespiteCallbacks(int freeUses)
        {
            string prefix = freeUses == 2 ? $"SE220.Tests.PaidHeal.{Guid.NewGuid():N}" : null;
            string reserveKey = prefix != null ? $"{prefix}.SupplyReserve.v1" : null;
            if (reserveKey != null)
                PlayerPrefs.SetInt(reserveKey, 1);

            try
            {
                var f = CreateFixture(prefix, paidHealGoldCost: 25);
                var label = f.PromptGo.GetComponentInChildren<Text>(true);
                var (visual, _, openedSprite) = AttachChestVisual(f.Chest);
                Wallet.AddGold(24);
                Wallet.AddGems(7);

                Assert.AreEqual(freeUses, f.Chest.RemainingUses);
                for (int i = 0; i < freeUses; i++)
                {
                    Assert.IsFalse(f.Chest.HasPaidHeal);
                    SpendOneFlask(f.Health, f.Flasks, 30);
                    Assert.IsTrue(f.Chest.TryInteract());
                    Assert.AreEqual(f.Flasks.MaxFlasks, f.Flasks.CurrentFlasks);
                    Assert.AreEqual(24, Wallet.Gold);
                }

                Assert.IsTrue(f.Chest.IsConsumed);
                Assert.IsTrue(f.Chest.HasPaidHeal);
                Assert.IsFalse(f.Chest.GlowVisible);
                Assert.AreSame(openedSprite, visual.sprite);
                Assert.IsFalse(f.Chest.TryInteract(), "A full-flask attempt must not charge gold.");
                Assert.AreEqual(HealingChest.FullFlasksMessage, f.Chest.LastFeedbackMessage);
                Assert.AreEqual(24, Wallet.Gold);

                SpendOneFlask(f.Health, f.Flasks, 30);
                Assert.IsFalse(f.Chest.TryInteract());
                Assert.IsTrue(f.Chest.PromptVisible);
                Assert.AreEqual("Cần 25 vàng", label.text);
                Assert.AreEqual(1, f.Flasks.CurrentFlasks);
                Assert.AreEqual(24, Wallet.Gold);
                Assert.IsTrue(f.Chest.HasPaidHeal);

                Wallet.AddGold(26);
                f.Chest.RefreshVisualState();
                Assert.AreEqual("[E] Hồi bình máu · 25 vàng", label.text);
                var otherHealth = Track(new GameObject("OtherHealth")).AddComponent<Health>();
                otherHealth.Initialize(100, 0f);
                Assert.IsTrue(otherHealth.TakeDamage(new DamageInfo(30, 1, 0f, 0f, false, null)));
                Assert.IsFalse(f.Chest.TryInteract(f.PlayerGo, otherHealth, f.PlayerCol));
                f.PlayerGo.transform.position = new Vector3(75f, 0f, 0f);
                Assert.IsFalse(f.Chest.TryInteract());
                f.PlayerGo.transform.position = new Vector3(72f, 0f, 0f);
                Assert.AreEqual(50, Wallet.Gold);

                int walletEvents = 0;
                int healEvents = 0;
                int flaskEvents = 0;
                bool reenteredWallet = true;
                bool reenteredFlask = true;
                void OnWallet(int gold, int gems)
                {
                    walletEvents++;
                    reenteredWallet = f.Chest.TryInteract();
                }
                void OnFlaskChanged(int current, int max)
                {
                    flaskEvents++;
                    reenteredFlask = f.Chest.TryInteract();
                }
                f.Chest.Healed += () => healEvents++;
                Wallet.Changed += OnWallet;
                f.Flasks.Changed += OnFlaskChanged;
                try
                {
                    Assert.IsTrue(f.Chest.TryInteract());
                }
                finally
                {
                    Wallet.Changed -= OnWallet;
                    f.Flasks.Changed -= OnFlaskChanged;
                }

                Assert.AreEqual(1, walletEvents);
                Assert.AreEqual(1, flaskEvents);
                Assert.AreEqual(1, healEvents);
                Assert.IsFalse(reenteredWallet);
                Assert.IsFalse(reenteredFlask);
                Assert.AreEqual(25, Wallet.Gold);
                Assert.AreEqual(7, Wallet.Gems);
                Assert.AreEqual(f.Flasks.MaxFlasks, f.Flasks.CurrentFlasks);
                Assert.IsFalse(f.Chest.HasPaidHeal);
                Assert.IsFalse(f.Chest.GlowVisible);
                Assert.AreSame(openedSprite, visual.sprite);
                SpendOneFlask(f.Health, f.Flasks, 30);
                Assert.IsFalse(f.Chest.TryInteract());
                f.Chest.RefreshVisualState();
                Assert.IsFalse(f.Chest.PromptVisible);
                Assert.AreEqual(25, Wallet.Gold);
            }
            finally
            {
                if (reserveKey != null)
                {
                    PlayerPrefs.DeleteKey(reserveKey);
                    PlayerPrefs.Save();
                }
            }
        }

        [Test]
        public void SupplyReserve_AddsOneUsePerRun_AndKeepsPromptAndGlowUntilExhausted()
        {
            string prefix = $"SE220.Tests.HealingChest.{Guid.NewGuid():N}";
            string reserveKey = $"{prefix}.SupplyReserve.v1";
            PlayerPrefs.SetInt(reserveKey, 1);
            try
            {
                var f = CreateFixture(prefix);
                var label = f.PromptGo.GetComponentInChildren<Text>(true);
                var (visual, closedSprite, openedSprite) = AttachChestVisual(f.Chest);
                Assert.AreEqual(2, f.Chest.RemainingUses);
                Assert.IsFalse(f.Chest.TryInteract());
                Assert.AreEqual(HealingChest.FullFlasksMessage, f.Chest.LastFeedbackMessage);
                Assert.AreEqual(2, f.Chest.RemainingUses);

                SpendOneFlask(f.Health, f.Flasks, 35);
                f.Chest.RefreshVisualState();
                Assert.IsTrue(f.Chest.PromptVisible);
                Assert.AreEqual("[E] Hồi bình máu (còn 2)", label.text);

                int remainingDuringFirstRefill = -1;
                bool reentered = false;
                f.Flasks.Changed += (current, max) =>
                {
                    if (current != max || remainingDuringFirstRefill >= 0)
                        return;
                    remainingDuringFirstRefill = f.Chest.RemainingUses;
                    SpendOneFlask(f.Health, f.Flasks, 20);
                    reentered = f.Chest.TryInteract();
                };

                Assert.IsTrue(f.Chest.TryInteract());
                Assert.AreEqual(1, remainingDuringFirstRefill);
                Assert.IsFalse(reentered);
                Assert.AreEqual(1, f.Chest.RemainingUses);
                Assert.IsFalse(f.Chest.IsConsumed);
                Assert.IsTrue(f.Chest.GlowVisible);
                Assert.IsTrue(f.Chest.PromptVisible);
                Assert.AreEqual("[E] Hồi bình máu (còn 1)", label.text);
                Assert.AreSame(closedSprite, visual.sprite);
                Assert.AreEqual(Color.white, visual.color);

                Assert.IsTrue(f.Chest.TryInteract());
                Assert.AreEqual(f.Flasks.MaxFlasks, f.Flasks.CurrentFlasks);
                Assert.IsTrue(f.Chest.IsConsumed);
                Assert.IsFalse(f.Chest.GlowVisible);
                Assert.IsFalse(f.Chest.PromptVisible);
                Assert.AreSame(openedSprite, visual.sprite);
                Assert.AreNotEqual(Color.white, visual.color);
                SpendOneFlask(f.Health, f.Flasks, 20);
                Assert.IsFalse(f.Chest.TryInteract());
                Assert.AreEqual(2, CreateFixture(prefix).Chest.RemainingUses);
            }
            finally
            {
                PlayerPrefs.DeleteKey(reserveKey);
                PlayerPrefs.Save();
            }
        }

        [Test]
        public void U05_HealingChest_AtFullFlasks_ShowsFullMessage_KeepsReward_AndRefillsAfterFlaskSpend()
        {
            var f = CreateFixture();
            Assert.AreEqual(f.Flasks.MaxFlasks, f.Flasks.CurrentFlasks);

            int healEvents = 0;
            string shownFeedback = null;
            f.Chest.Healed += () => healEvents++;
            f.Chest.FeedbackShown += msg => shownFeedback = msg;

            // Interact at full flasks -> shows "Bình máu đã đầy", keeps reward and glow, does not spend stock.
            Assert.IsFalse(f.Chest.TryInteract(), "[U05/FullFlasks] expected=false");
            Assert.AreEqual(HealingChest.FullFlasksMessage, shownFeedback, "[U05/FullFlasks] feedback expected='Bình máu đã đầy'");
            Assert.AreEqual(HealingChest.FullFlasksMessage, f.Chest.LastFeedbackMessage);
            Assert.IsTrue(f.Chest.HasReward);
            Assert.IsTrue(f.Chest.GlowVisible);
            Assert.AreEqual(0, healEvents);

            // Spend a flask -> prompt appears, next interact refills flasks to Max once.
            SpendOneFlask(f.Health, f.Flasks, 30);
            Assert.AreEqual(1, f.Flasks.CurrentFlasks);
            f.Chest.RefreshVisualState();
            Assert.IsTrue(f.Chest.PromptVisible, "[U05/SpentFlask] prompt must appear.");

            Assert.IsTrue(f.Chest.TryInteract(), "[U05/AfterFlaskSpend] expected=true");
            Assert.AreEqual(f.Flasks.MaxFlasks, f.Flasks.CurrentFlasks);
            Assert.AreEqual(1, healEvents);
            Assert.IsTrue(f.Chest.IsConsumed);
        }

        [Test]
        public void U06_HealingChest_DeferredGrantRevalidatesConditions_AndAllowsRetryOnReturn()
        {
            // Variant 1: Other actor attempts deferred grant.
            {
                var f = CreateFixture();
                SpendOneFlask(f.Health, f.Flasks, 30);
                var otherGo = Track(new GameObject("OtherActor"));
                otherGo.transform.position = new Vector3(72f, 0f, 0f);
                var otherCol = otherGo.AddComponent<BoxCollider2D>();
                var otherHealth = otherGo.AddComponent<Health>();
                otherHealth.Initialize(100, 0f);
                otherHealth.TakeDamage(new DamageInfo(25, 1, 0f, 0f, false, null));

                var deferred = f.Chest.CreateDeferredGrant(otherGo, otherHealth, otherCol);
                Assert.IsFalse(deferred(), "[U06/OtherActor] expected=false");
                Assert.AreEqual(75, otherHealth.Current);
                Assert.AreEqual(1, f.Flasks.CurrentFlasks);
                Assert.IsTrue(f.Chest.HasReward);
            }

            // Variant 2: Player leaves trigger before deferred grant executes, then returns and presses again.
            {
                var f = CreateFixture();
                SpendOneFlask(f.Health, f.Flasks, 30);
                var deferred = f.Chest.CreateDeferredGrant(f.PlayerGo, f.Health, f.PlayerCol);

                // Move outside trigger (trigger is [70.75, 73.25]).
                f.PlayerGo.transform.position = new Vector3(65f, 0f, 0f);
                Assert.IsFalse(deferred(), "[U06/LeftTrigger] expected=false");
                Assert.AreEqual(1, f.Flasks.CurrentFlasks);
                Assert.IsTrue(f.Chest.HasReward);

                // Return into trigger -> fresh interact succeeds once.
                f.PlayerGo.transform.position = new Vector3(72f, 0f, 0f);
                Assert.IsTrue(f.Chest.TryInteract(), "[U06/Returned] expected=true");
                Assert.AreEqual(f.Flasks.MaxFlasks, f.Flasks.CurrentFlasks);
                Assert.IsTrue(f.Chest.IsConsumed);
            }

            // Variant 3: Player dies before deferred grant executes.
            {
                var f = CreateFixture();
                SpendOneFlask(f.Health, f.Flasks, 30);
                var deferred = f.Chest.CreateDeferredGrant(f.PlayerGo, f.Health, f.PlayerCol);

                f.Health.TakeDamage(new DamageInfo(999, 1, 0f, 0f, false, null));
                Assert.AreEqual(0, f.Health.Current);
                Assert.IsFalse(deferred(), "[U06/PlayerDead] expected=false");
                Assert.AreEqual(0, f.Health.Current);
                Assert.AreEqual(1, f.Flasks.CurrentFlasks);
                Assert.IsTrue(f.Chest.HasReward);
            }

            // Variant 4: Run ends/locks before deferred grant executes.
            {
                var f = CreateFixture();
                SpendOneFlask(f.Health, f.Flasks, 30);
                var deferred = f.Chest.CreateDeferredGrant(f.PlayerGo, f.Health, f.PlayerCol);

                f.Run.RequestWin(5);
                f.Run.ResolvePendingOutcome(6);
                Assert.AreEqual(LevelPhase.Ended, f.Run.Phase);
                Assert.IsFalse(deferred(), "[U06/RunEnded] expected=false");
                Assert.AreEqual(1, f.Flasks.CurrentFlasks);
                Assert.IsTrue(f.Chest.HasReward);
            }

            // Variant 5: Player flasks refilled from another source before deferred grant executes.
            {
                var f = CreateFixture();
                SpendOneFlask(f.Health, f.Flasks, 30);
                var deferred = f.Chest.CreateDeferredGrant(f.PlayerGo, f.Health, f.PlayerCol);

                f.Flasks.RefillToFull();
                Assert.IsFalse(deferred(), "[U06/RefilledExternally] expected=false");
                Assert.AreEqual(HealingChest.FullFlasksMessage, f.Chest.LastFeedbackMessage);
                Assert.AreEqual(f.Flasks.MaxFlasks, f.Flasks.CurrentFlasks);
                Assert.IsTrue(f.Chest.HasReward);
            }

            // Variant 6: Initial press from outside trigger.
            {
                var f = CreateFixture();
                SpendOneFlask(f.Health, f.Flasks, 30);
                f.PlayerGo.transform.position = new Vector3(60f, 0f, 0f);
                Assert.IsFalse(f.Chest.TryInteract(), "[U06/PressOutside] expected=false");
                Assert.AreEqual(1, f.Flasks.CurrentFlasks);
                Assert.IsTrue(f.Chest.HasReward);
            }
        }

        [Test]
        public void U07_HealingChest_GuardsReentrancyInsideFlaskChangedCallback()
        {
            var f = CreateFixture();
            SpendOneFlask(f.Health, f.Flasks, 40);
            Assert.AreEqual(1, f.Flasks.CurrentFlasks);

            int maxTransitions = 0;
            bool reenteredWhileMissing = false;
            bool reenteredResult = true;
            bool guardFlag = false;

            f.Flasks.Changed += (current, max) =>
            {
                if (current == max)
                {
                    maxTransitions++;
                    if (!guardFlag)
                    {
                        guardFlag = true;
                        SpendOneFlask(f.Health, f.Flasks, 20);
                        Assert.AreEqual(1, f.Flasks.CurrentFlasks);
                        reenteredWhileMissing = !f.Flasks.IsFull;
                        reenteredResult = f.Chest.TryInteract();
                    }
                }
            };

            Assert.IsTrue(f.Chest.TryInteract(), "[U07/OuterInteract] expected=true");
            Assert.IsTrue(reenteredWhileMissing, "[U07/ReentryConfirmed] nested call must happen while missing flasks.");
            Assert.IsFalse(reenteredResult, "[U07/NestedResult] nested interact must be rejected.");
            Assert.AreEqual(1, maxTransitions, "[U07/MaxTransitions] RefillToFull to Max must occur exactly once.");
            Assert.AreEqual(1, f.Flasks.CurrentFlasks, "[U07/FinalFlasks] Flasks must stay at 1 after nested spend.");
            Assert.IsTrue(f.Chest.IsConsumed, "[U07/Consumed] chest ends consumed.");
            Assert.IsFalse(f.Chest.PromptVisible, "[U07/PromptOff]");
            Assert.IsFalse(f.Chest.GlowVisible, "[U07/GlowOff]");
        }

        [Test]
        public void TryInteract_WhenRefilled_SwapsVisualSpriteAndTint()
        {
            var f = CreateFixture();
            var (visualSr, _, openedSprite) = AttachChestVisual(f.Chest);

            SpendOneFlask(f.Health, f.Flasks, 35);
            Assert.IsTrue(f.Chest.TryInteract(), "[T1.5/ChestFlaskRefill]");

            Assert.AreSame(openedSprite, visualSr.sprite, "[T1.5/ChestSprite] HealingChest must swap to _openedSprite on refill.");
            var expectedTint = new Color(0.55f, 0.58f, 0.62f, 1f);
            Assert.AreEqual(expectedTint.r, visualSr.color.r, 1e-3f, "[T1.5/ChestTintR]");
            Assert.AreEqual(expectedTint.g, visualSr.color.g, 1e-3f, "[T1.5/ChestTintG]");
            Assert.AreEqual(expectedTint.b, visualSr.color.b, 1e-3f, "[T1.5/ChestTintB]");
            Assert.AreEqual(expectedTint.a, visualSr.color.a, 1e-3f, "[T1.5/ChestTintA]");
        }

        private (SpriteRenderer Visual, Sprite Closed, Sprite Opened) AttachChestVisual(HealingChest chest)
        {
            var visualGo = Track(new GameObject("Visual"));
            visualGo.transform.SetParent(chest.transform, false);
            var visualSr = visualGo.AddComponent<SpriteRenderer>();
            var closedSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0f), 24f);
            var openedSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0f), 24f);
            _createdSprites.Add(closedSprite);
            _createdSprites.Add(openedSprite);
            visualSr.sprite = closedSprite;
            visualSr.color = Color.white;

            var so = new SerializedObject(chest);
            so.FindProperty("_visualRenderer").objectReferenceValue = visualSr;
            so.FindProperty("_openedSprite").objectReferenceValue = openedSprite;
            so.ApplyModifiedPropertiesWithoutUndo();
            return (visualSr, closedSprite, openedSprite);
        }

        [Test]
        public void PlayerController_TeleportTo_SyncsColliderBoundsImmediately()
        {
#pragma warning disable CS0618
            bool previousAutoSync = Physics2D.autoSyncTransforms;
            Physics2D.autoSyncTransforms = false;
#pragma warning restore CS0618
            try
            {
                var player = CreatePlayerFromPrefab(Vector2.zero);
                Assert.IsTrue(player.gameObject.CompareTag("Player"), "Player.prefab root must carry the Player tag.");

                var col = player.GetComponent<BoxCollider2D>();
                Physics2D.SyncTransforms();

                var destination = new Vector2(25f, 12f);
                player.TeleportTo(destination, -1);

                Vector2 expectedCenter = destination + col.offset;
                Assert.AreEqual(expectedCenter.x, col.bounds.center.x, 1e-3f,
                    "TeleportTo must sync BoxCollider2D.bounds.center.x even when Physics2D.autoSyncTransforms is false.");
                Assert.AreEqual(expectedCenter.y, col.bounds.center.y, 1e-3f,
                    "TeleportTo must sync BoxCollider2D.bounds.center.y even when Physics2D.autoSyncTransforms is false.");
                Assert.AreEqual(-1, player.Context.FacingDirection);
            }
            finally
            {
#pragma warning disable CS0618
                Physics2D.autoSyncTransforms = previousAutoSync;
#pragma warning restore CS0618
            }
        }

        [Test]
        public void StateMachine_ForceChangeBeforeTick_DoesNotBlockTransitionInsideTick()
        {
            // 1. Core StateMachine
            var core = new StateMachine();
            IState coreB = null;
            IState coreC = null;
            bool coreFirst = false;
            bool coreSecond = true;
            bool coreNextTick = false;

            var coreForced = new CallbackCoreState(() =>
            {
                coreFirst = core.ChangeState(coreB);
                coreSecond = core.ChangeState(coreC);
            });
            coreB = new CallbackCoreState(() => coreNextTick = core.ChangeState(coreC));
            coreC = new CallbackCoreState(null);

            core.ForceChangeState(coreForced);
            core.Tick();
            Assert.IsTrue(coreFirst, "ForceChangeState before Tick must not block ChangeState inside Tick.");
            Assert.IsFalse(coreSecond, "A second ChangeState inside the same Tick must be rejected.");
            Assert.AreSame(coreB, core.Current);

            core.Tick();
            Assert.IsTrue(coreNextTick, "A subsequent Tick on the same frame must allow another transition.");
            Assert.AreSame(coreC, core.Current);

            // 2. PlayerStateMachine
            var player = CreatePlayerFromPrefab(Vector2.zero);
            var playerMachine = (PlayerStateMachine)typeof(PlayerController)
                .GetField("_machine", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(player);
            IPlayerState playerB = null;
            IPlayerState playerC = null;
            bool playerFirst = false;
            bool playerSecond = true;
            bool playerNextTick = false;

            var playerForced = new CallbackPlayerState(() =>
            {
                playerFirst = playerMachine.ChangeState(playerB);
                playerSecond = playerMachine.ChangeState(playerC);
            });
            playerB = new CallbackPlayerState(() => playerNextTick = playerMachine.ChangeState(playerC));
            playerC = new CallbackPlayerState(null);

            playerMachine.ForceChangeState(playerForced);
            playerMachine.Tick();
            Assert.IsTrue(playerFirst, "PlayerStateMachine ForceChangeState before Tick must not block ChangeState inside Tick.");
            Assert.IsFalse(playerSecond, "PlayerStateMachine must reject a second ChangeState inside the same Tick.");
            Assert.AreSame(playerB, playerMachine.Current);

            playerMachine.Tick();
            Assert.IsTrue(playerNextTick, "PlayerStateMachine must allow a transition on the next Tick.");
            Assert.AreSame(playerC, playerMachine.Current);
        }

        [Test]
        public void Projectile_DeactivateViaSetActiveFalse_ReleasesBackToPool()
        {
            var projGo = Track(new GameObject("PooledArrow"));
            var body = projGo.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            var col = projGo.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            var proj = projGo.AddComponent<Projectile>();

            // Leave _renderer null so Setup does not spawn an unparented TrailRibbon view in EditMode.
            typeof(Projectile).GetField("_mode", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(proj, Projectile.Mode.Straight);

            int releasedCount = 0;
            proj.Setup(_ => releasedCount++, null, 0, 0);
            proj.LaunchStraight(Vector2.zero, new Vector2(8f, 0f), 10, 1f, null);
            Assert.IsTrue(proj.IsLive);
            Assert.IsTrue(proj.gameObject.activeSelf);

            proj.gameObject.SetActive(false);
            // EditMode SetActive(false) does not trigger OnDisable on non-[ExecuteAlways] components.
            InvokeNonPublic(proj, "OnDisable");
            Assert.IsFalse(proj.IsLive, "Disabling a live Projectile via SetActive(false) must mark it non-live.");
            Assert.AreEqual(1, releasedCount, "Disabling a live Projectile via SetActive(false) must release it back to the pool once.");

            // Repeated OnDisable must be idempotent (no double-release).
            InvokeNonPublic(proj, "OnDisable");
            Assert.AreEqual(1, releasedCount, "Repeated OnDisable must not double-release a non-live Projectile.");

            // Pooled reuse still works cleanly without re-entry issues.
            proj.LaunchStraight(Vector2.one, new Vector2(-6f, 0f), 10, 1f, null);
            Assert.IsTrue(proj.IsLive);
            proj.gameObject.SetActive(false);
            InvokeNonPublic(proj, "OnDisable");
            Assert.IsFalse(proj.IsLive);
            Assert.AreEqual(2, releasedCount);
        }

        [Test]
        public void DamagePopup_Prewarm_RefillsPoolAfterSceneObjectsDestroyed()
        {
            DamagePopup.ClearPoolForTests();
            try
            {
                DamagePopup.Prewarm();
                var initial = Object.FindObjectsByType<DamagePopup>(FindObjectsInactive.Include);
                Assert.AreEqual(8, initial.Length, "Initial Prewarm must populate PrewarmCount (8) instances.");

                // Simulate scene unload destroying pooled GameObjects while s_font remains initialized.
                foreach (var popup in initial)
                {
                    if (popup != null)
                        Object.DestroyImmediate(popup.gameObject);
                }
                Assert.AreEqual(0, Object.FindObjectsByType<DamagePopup>(FindObjectsInactive.Include).Length);

                DamagePopup.Prewarm();
                var refilled = Object.FindObjectsByType<DamagePopup>(FindObjectsInactive.Include);
                Assert.AreEqual(8, refilled.Length, "Prewarm after scene object destruction must refill live pooled instances.");

                DamagePopup.Spawn(Vector3.zero, 42, 1, false);
                int activeCount = 0;
                foreach (var popup in Object.FindObjectsByType<DamagePopup>(FindObjectsInactive.Include))
                {
                    if (popup.gameObject.activeSelf)
                        activeCount++;
                }
                Assert.AreEqual(1, activeCount, "Spawn after refill must activate a pooled DamagePopup.");
            }
            finally
            {
                DamagePopup.ClearPoolForTests();
            }
        }

        [Test]
        public void HealingChest_BlocksPromptAndInteraction_DuringScriptedOrUpgradeLock()
        {
            var player = CreatePlayerFromPrefab(new Vector2(72f, 0f));
            var health = player.Health;
            var playerCol = player.GetComponent<BoxCollider2D>();

            var runGo = Track(new GameObject("Run"));
            var run = runGo.AddComponent<LevelRunController>();
            run.Configure(player, health);
            Assert.IsTrue(run.TickIntro(new DummyPlayState(), 0f));

            var chestGo = Track(new GameObject("I3_HealingChest"));
            chestGo.transform.position = new Vector3(72f, 0f, 0f);
            var trigger = chestGo.AddComponent<BoxCollider2D>();
            trigger.isTrigger = true;
            trigger.offset = new Vector2(0f, 0.75f);
            trigger.size = new Vector2(2.5f, 1.5f);

            var promptGo = Track(new GameObject("Prompt"));
            promptGo.transform.SetParent(chestGo.transform, false);
            var glowGo = Track(new GameObject("Glow"));
            glowGo.transform.SetParent(chestGo.transform, false);

            var chest = chestGo.AddComponent<HealingChest>();
            chest.Configure(run, player, trigger, null, promptGo, glowGo, health, playerCol);

            Assert.IsTrue(health.TakeDamage(new DamageInfo(35, 1, 0f, 0f, false, null)));
            Assert.IsTrue(player.Flasks.TryStartDrink(false));
            Assert.IsTrue(player.Flasks.TickDrink(PlayerFlaskInventory.DrinkDurationSeconds));
            Assert.AreEqual(1, player.Flasks.CurrentFlasks);

            chest.RefreshVisualState();
            Assert.IsTrue(chest.PromptVisible, "Precondition: prompt visible while missing flask charges and unlocked.");

            // 1. Scripted sequence lock hides prompt and blocks interaction.
            player.EnterTransitionLock();
            Assert.IsTrue(player.IsInScriptedSequence);
            chest.RefreshVisualState();
            Assert.IsFalse(chest.PromptVisible, "Prompt must hide during scripted sequence.");
            Assert.IsFalse(promptGo.activeSelf);
            Assert.IsFalse(chest.TryInteract(), "TryInteract must fail during scripted sequence.");
            Assert.AreEqual(1, player.Flasks.CurrentFlasks);
            Assert.IsTrue(chest.HasReward);

            player.EndScriptedSequence();
            Assert.IsFalse(player.IsInScriptedSequence);
            chest.RefreshVisualState();
            Assert.IsTrue(chest.PromptVisible, "Prompt must return once scripted sequence ends.");

            // 2. Scroll upgrade choice lock hides prompt and blocks interaction.
            var scrollGo = Track(new GameObject("DummyScroll"));
            var scroll = scrollGo.AddComponent<PowerScrollPickup>();
            player.RunStats.ChoiceOpened += _ => { };
            var tryBeginChoice = typeof(PlayerRunStats).GetMethod("TryBeginChoice", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(tryBeginChoice);
            Assert.IsTrue((bool)tryBeginChoice.Invoke(player.RunStats, new object[] { scroll }));
            Assert.IsTrue(player.RunStats.BlocksGameplayInput);

            chest.RefreshVisualState();
            Assert.IsFalse(chest.PromptVisible, "Prompt must hide while scroll upgrade menu is open.");
            Assert.IsFalse(promptGo.activeSelf);
            Assert.IsFalse(chest.TryInteract(), "TryInteract must fail while scroll upgrade menu is open.");
            Assert.AreEqual(1, player.Flasks.CurrentFlasks);
            Assert.IsTrue(chest.HasReward);

            player.RunStats.CancelChoice();
            Assert.IsTrue(player.RunStats.BlocksGameplayInput, "Same-frame close guard keeps gameplay input blocked.");
            chest.RefreshVisualState();
            Assert.IsFalse(chest.PromptVisible);
            Assert.IsFalse(chest.TryInteract());

            var closedFrameField = typeof(PlayerRunStats).GetField("_closedFrame", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(closedFrameField);
            closedFrameField.SetValue(player.RunStats, -1);
            Assert.IsFalse(player.RunStats.BlocksGameplayInput);

            chest.RefreshVisualState();
            Assert.IsTrue(chest.PromptVisible, "Prompt must return once upgrade input lock clears.");
            Assert.IsTrue(chest.TryInteract(), "Chest must refill flasks once all input locks clear.");
            Assert.AreEqual(player.Flasks.MaxFlasks, player.Flasks.CurrentFlasks);
            Assert.IsTrue(chest.IsConsumed);
        }

        [TestCase(0)]
        [TestCase(1)]
        public void FlaskCapacityPickup_UpgradesFromSpentFlasksTo3Of3Full_SingleClaim_AndRejectsDeadOrBlocked(int initialFlasksRemaining)
        {
            var player = CreatePlayerFromPrefab(new Vector2(54.25f, 24.0f));
            var health = player.Health;
            var playerCol = player.GetComponent<BoxCollider2D>();

            var runGo = Track(new GameObject("PickupRun"));
            var run = runGo.AddComponent<LevelRunController>();
            run.Configure(player, health);
            Assert.IsTrue(run.TickIntro(new DummyPlayState(), 0f));

            // Drain flasks down to initialFlasksRemaining (0/2 or 1/2).
            int toSpend = 2 - initialFlasksRemaining;
            for (int i = 0; i < toSpend; i++)
                SpendOneFlask(health, player.Flasks, 25);
            Assert.AreEqual(initialFlasksRemaining, player.Flasks.CurrentFlasks);
            Assert.AreEqual(2, player.Flasks.MaxFlasks);

            var pickupGo = Track(new GameObject("I28_FlaskCapacityPickup"));
            pickupGo.transform.position = new Vector3(54.25f, 24.0f, 0f);
            var trigger = pickupGo.AddComponent<BoxCollider2D>();
            trigger.isTrigger = true;
            trigger.offset = new Vector2(0f, 0.75f);
            trigger.size = new Vector2(2.2f, 1.5f);

            var promptGo = Track(new GameObject("Prompt"));
            promptGo.transform.SetParent(pickupGo.transform, false);
            var promptText = Track(new GameObject("Label", typeof(RectTransform))).AddComponent<Text>();
            promptText.transform.SetParent(promptGo.transform, false);
            var glowGo = Track(new GameObject("Glow"));
            glowGo.transform.SetParent(pickupGo.transform, false);
            var visualGo = Track(new GameObject("Visual"));
            visualGo.transform.SetParent(pickupGo.transform, false);
            visualGo.AddComponent<SpriteRenderer>();

            var pickup = pickupGo.AddComponent<FlaskCapacityPickup>();
            int collectedCount = 0;
            pickup.Collected += () => collectedCount++;
            pickup.Configure(run, player, trigger, null, promptGo, glowGo, health, playerCol, player.Flasks, visualGo);

            Assert.AreEqual(FlaskCapacityPickup.DefaultPromptText, promptText.text);
            Assert.IsTrue(pickup.PromptVisible);
            Assert.IsTrue(pickup.GlowVisible);

            // Negative control 1: outside trigger zone -> cannot claim.
            player.transform.position = new Vector3(48f, 24f, 0f);
            pickup.RefreshVisualState();
            Assert.IsFalse(pickup.PromptVisible);
            Assert.IsFalse(pickup.TryInteract());
            Assert.AreEqual(initialFlasksRemaining, player.Flasks.CurrentFlasks);
            Assert.AreEqual(2, player.Flasks.MaxFlasks);

            // Negative control 2: scripted sequence lock inside trigger -> blocked.
            player.transform.position = new Vector3(54.25f, 24f, 0f);
            player.EnterTransitionLock();
            pickup.RefreshVisualState();
            Assert.IsFalse(pickup.PromptVisible);
            Assert.IsFalse(pickup.TryInteract());
            player.EndScriptedSequence();

            // Positive control (0/2 -> 3/3 AND 1/2 -> 3/3 full on single claim).
            pickup.RefreshVisualState();
            Assert.IsTrue(pickup.PromptVisible);
            Assert.IsTrue(pickup.TryInteract());
            Assert.AreEqual(1, collectedCount);
            Assert.IsTrue(pickup.IsCollected);
            Assert.IsFalse(pickup.IsAvailable);
            Assert.IsFalse(pickup.PromptVisible);
            Assert.IsFalse(pickup.GlowVisible);
            Assert.IsFalse(visualGo.activeSelf);
            Assert.AreEqual(3, player.Flasks.MaxFlasks);
            Assert.AreEqual(3, player.Flasks.CurrentFlasks);

            // Negative control 3: duplicate claim ignored.
            Assert.IsFalse(pickup.TryInteract());
            Assert.AreEqual(1, collectedCount);
        }

        [Test]
        public void FlaskCapacityPickup_RejectsDeadPlayerAndMissingTriggerOverlap()
        {
            var player = CreatePlayerFromPrefab(new Vector2(54.25f, 24.0f));
            var health = player.Health;
            var playerCol = player.GetComponent<BoxCollider2D>();

            var runGo = Track(new GameObject("DeadPickupRun"));
            var run = runGo.AddComponent<LevelRunController>();
            run.Configure(player, health);
            Assert.IsTrue(run.TickIntro(new DummyPlayState(), 0f));

            var pickupGo = Track(new GameObject("I28_FlaskCapacityPickup_Dead"));
            pickupGo.transform.position = new Vector3(54.25f, 24.0f, 0f);
            var trigger = pickupGo.AddComponent<BoxCollider2D>();
            trigger.isTrigger = true;
            trigger.offset = new Vector2(0f, 0.75f);
            trigger.size = new Vector2(2.2f, 1.5f);

            var pickup = pickupGo.AddComponent<FlaskCapacityPickup>();
            pickup.Configure(run, player, trigger, null, null, null, health, playerCol, player.Flasks);

            health.TakeDamage(new DamageInfo(999, -1, 0f, 0f, false, null));
            Assert.IsFalse(health.IsAlive);
            pickup.RefreshVisualState();
            Assert.IsFalse(pickup.PromptVisible);
            Assert.IsFalse(pickup.TryInteract());
            Assert.IsTrue(pickup.IsAvailable);
            Assert.AreEqual(2, player.Flasks.MaxFlasks);
        }

        private PlayerController CreatePlayerFromPrefab(Vector2 position)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            Assert.IsNotNull(prefab, $"Missing {PlayerPrefabPath}");
            var playerGo = Track((GameObject)PrefabUtility.InstantiatePrefab(prefab));
            playerGo.transform.position = new Vector3(position.x, position.y, 0f);

            var player = playerGo.GetComponent<PlayerController>();
            var health = playerGo.GetComponent<Health>();
            var input = playerGo.GetComponent<PlayerInputReader>();

            InvokeNonPublic(health, "Awake");
            InvokeNonPublic(input, "Awake");
            InvokeNonPublic(player, "Awake");
            return player;
        }

        [Test]
        public void PlayerSpawnHead_BlockedBehindByRoomWall_DropsInsideOpenSideAndNeverBehindWall()
        {
            const int groundLayer = 6;

            var floor = Track(new GameObject("RoomA_Floor"));
            floor.layer = groundLayer;
            floor.transform.position = new Vector3(10f, -0.5f, 0f);
            floor.AddComponent<BoxCollider2D>().size = new Vector2(20f, 1f);

            var leftWall = Track(new GameObject("RoomA_LeftWall"));
            leftWall.layer = groundLayer;
            leftWall.transform.position = new Vector3(-0.25f, 3f, 0f);
            leftWall.AddComponent<BoxCollider2D>().size = new Vector2(0.5f, 6f);

            var ceiling = Track(new GameObject("RoomA_Ceiling"));
            ceiling.layer = groundLayer;
            ceiling.transform.position = new Vector3(10f, 6f, 0f);
            ceiling.AddComponent<BoxCollider2D>().size = new Vector2(20f, 1f);

            var player = CreatePlayerFromPrefab(new Vector2(3f, 0f));
            var spawnHead = player.GetComponentInChildren<PlayerSpawnHead>(true);
            Assert.IsNotNull(spawnHead);
            InvokeNonPublic(spawnHead, "Awake");
            Physics2D.SyncTransforms();

            try
            {
                spawnHead.Play(player.Context);
                InvokeNonPublic(spawnHead, "Begin");

                var posField = typeof(PlayerSpawnHead).GetField("_position", BindingFlags.Instance | BindingFlags.NonPublic);
                var dirField = typeof(PlayerSpawnHead).GetField("_direction", BindingFlags.Instance | BindingFlags.NonPublic);
                var dropPos = (Vector2)posField.GetValue(spawnHead);
                int hopDir = (int)dirField.GetValue(spawnHead);

                Assert.Greater(dropPos.x, 0.5f,
                    "Spawn head must never drop behind Room A's left wall into empty void.");
                Assert.AreEqual(8.24f, dropPos.x, 0.05f,
                    "When behind-player crawl crosses the left wall, spawn head must choose the open right side inside Room A.");
                Assert.Less(dropPos.y, 5.5f,
                    "Spawn head must drop below Room A's ceiling (y = 5.5).");
                Assert.AreEqual(-1, hopDir,
                    "Head dropping on the right side must hop left toward the player's neck.");
                Assert.IsTrue(spawnHead.Renderer.flipX,
                    "Head hopping left must flip sprite to face toward the body.");
            }
            finally
            {
                var shardsField = typeof(PlayerSpawnHead).GetField("_shards", BindingFlags.Instance | BindingFlags.NonPublic);
                var shardSpritesField = typeof(PlayerSpawnHead).GetField("_shardSprites", BindingFlags.Instance | BindingFlags.NonPublic);
                if (shardsField?.GetValue(spawnHead) is SpriteRenderer[] shards)
                {
                    foreach (var s in shards)
                    {
                        if (s != null)
                            Object.DestroyImmediate(s.gameObject);
                    }
                    shardsField.SetValue(spawnHead, null);
                }
                if (shardSpritesField?.GetValue(spawnHead) is Sprite[] sprites)
                {
                    foreach (var sp in sprites)
                    {
                        if (sp != null)
                            Object.DestroyImmediate(sp);
                    }
                    shardSpritesField.SetValue(spawnHead, null);
                }
            }
        }

        private static void InvokeNonPublic(object target, string methodName)
        {
            var method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(method, $"Missing {target.GetType().Name}.{methodName}");
            method.Invoke(target, null);
        }

        private static void SpendOneFlask(Health health, PlayerFlaskInventory flasks, int damage = 30)
        {
            if (health.Current >= health.Max)
                Assert.IsTrue(health.TakeDamage(new DamageInfo(damage, 1, 0f, 0f, false, null)));
            Assert.IsTrue(flasks.TryStartDrink(false));
            Assert.IsTrue(flasks.TickDrink(PlayerFlaskInventory.DrinkDurationSeconds));
        }

        private (LevelRunController Run, GameObject PlayerGo, BoxCollider2D PlayerCol, Health Health, PlayerFlaskInventory Flasks, HealingChest Chest, GameObject PromptGo, GameObject GlowGo) CreateFixture(string profilePrefix = null, int paidHealGoldCost = 0)
        {
            var playerGo = Track(new GameObject("Player"));
            playerGo.transform.position = new Vector3(72f, 0f, 0f);
            var playerCol = playerGo.AddComponent<BoxCollider2D>();
            playerCol.size = new Vector2(0.8f, 1.6f);
            playerCol.offset = new Vector2(0f, 0.8f);
            var health = playerGo.AddComponent<Health>();
            health.Initialize(100, 0f);
            var flasks = new PlayerFlaskInventory(health);

            var runGo = Track(new GameObject("Run"));
            var run = runGo.AddComponent<LevelRunController>();
            run.Configure(null, health);
            if (profilePrefix != null)
            {
                var overrideProfile = typeof(LevelRunController).GetMethod("OverrideProfileKeyPrefix", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.IsNotNull(overrideProfile);
                overrideProfile.Invoke(run, new object[] { profilePrefix });
            }
            run.TickIntro(new DummyPlayState(), 0f);

            var chestGo = Track(new GameObject("I3_HealingChest"));
            chestGo.transform.position = new Vector3(72f, 0f, 0f);
            var trigger = chestGo.AddComponent<BoxCollider2D>();
            trigger.isTrigger = true;
            trigger.offset = new Vector2(0f, 0.75f);
            trigger.size = new Vector2(2.5f, 1.5f);

            var promptGo = Track(new GameObject("Prompt"));
            promptGo.transform.SetParent(chestGo.transform, false);
            var labelGo = Track(new GameObject("Label", typeof(RectTransform)));
            labelGo.transform.SetParent(promptGo.transform, false);
            labelGo.AddComponent<Text>().text = "[E] Hồi bình máu";
            var glowGo = Track(new GameObject("Glow"));
            glowGo.transform.SetParent(chestGo.transform, false);

            var chest = chestGo.AddComponent<HealingChest>();
            if (paidHealGoldCost > 0)
            {
                using var serializedChest = new SerializedObject(chest);
                serializedChest.FindProperty("_paidHealGoldCost").intValue = paidHealGoldCost;
                serializedChest.ApplyModifiedPropertiesWithoutUndo();
            }
            chest.Configure(run, null, trigger, null, promptGo, glowGo, health, playerCol, null, flasks);

            return (run, playerGo, playerCol, health, flasks, chest, promptGo, glowGo);
        }

        private GameObject Track(GameObject go)
        {
            _created.Add(go);
            return go;
        }
    }
}
