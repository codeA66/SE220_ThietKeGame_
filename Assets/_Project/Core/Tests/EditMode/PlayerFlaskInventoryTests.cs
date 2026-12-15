using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.Player;
using DeadCells.RunFlow;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DeadCells.Core.Tests
{
    public sealed class PlayerFlaskInventoryTests
    {
        private const string InputActionsPath = "Assets/_Project/Settings/Input/InputSystem_Actions.inputactions";
        private const string MovementConfigPath = "Assets/_Project/Features/Player/Data/PlayerMovementConfig.asset";
        private const string SwordDataPath = "Assets/_Project/Features/Combat/Data/Weapon_StartSword.asset";
        private const string BowDataPath = "Assets/_Project/Features/Combat/Data/Bow_StartBow.asset";
        private const string ArrowPrefabPath = "Assets/_Project/Features/Player/Prefabs/Projectile_PlayerArrow.prefab";
        private const string PlayerAnimatorPath = "Assets/_Project/Features/Player/Animations/Player.controller";

        [Serializable]
        private sealed class InputActionAssetJson
        {
            public InputMapJson[] maps;
        }

        [Serializable]
        private sealed class InputMapJson
        {
            public string name;
            public InputActionJson[] actions;
            public InputBindingJson[] bindings;
        }

        [Serializable]
        private sealed class InputActionJson
        {
            public string name;
            public string type;
            public string id;
        }

        [Serializable]
        private sealed class InputBindingJson
        {
            public string id;
            public string path;
            public string groups;
            public string action;
        }

        private GameObject _root;
        private float _savedTimeScale;

        [SetUp]
        public void SetUp()
        {
            _savedTimeScale = Time.timeScale;
            Time.timeScale = 1f;
            _root = new GameObject("__PlayerFlaskInventoryTestsRoot");
            AudioSettingsService.ResetStaticState();
            AudioSettingsService.ResetDefaults(savePrefs: false);
            ProceduralSfxLibrary.ResetCache();
            RunSession.ClearContinuation();
        }

        [TearDown]
        public void TearDown()
        {
            RunSession.ClearContinuation();
            AudioSettingsService.ResetStaticState();
            ProceduralSfxLibrary.ResetCache();
            Time.timeScale = _savedTimeScale;
            if (_root != null)
            {
                UnityEngine.Object.DestroyImmediate(_root);
            }
        }

        [Test]
        public void Health_Heal_ClampsToMax_FiresChangedOnlyWhenHealed_AndNeverRevivesDead()
        {
            Health health = _root.AddComponent<Health>();
            health.Initialize(100, 0f);

            int changedEvents = 0;
            int lastCurrent = -1;
            int lastMax = -1;
            health.Changed += (cur, max) =>
            {
                changedEvents++;
                lastCurrent = cur;
                lastMax = max;
            };

            // Negative controls at full HP or invalid amounts
            Assert.AreEqual(0, health.Heal(25), "Heal at full HP must return 0.");
            Assert.AreEqual(0, health.Heal(0), "Heal(0) must return 0.");
            Assert.AreEqual(0, health.Heal(-10), "Heal(<0) must return 0.");
            Assert.AreEqual(0, changedEvents, "Changed must not fire when healed == 0.");

            // Injure and heal partial amount
            Assert.IsTrue(health.TakeDamage(new DamageInfo(45, 1, 0f, 0f, false, _root)));
            changedEvents = 0;

            Assert.AreEqual(30, health.Heal(30));
            Assert.AreEqual(85, health.Current);
            Assert.AreEqual(1, changedEvents);
            Assert.AreEqual(85, lastCurrent);
            Assert.AreEqual(100, lastMax);

            // Overheal clamps cleanly to Max and handles int.MaxValue safely
            Assert.AreEqual(15, health.Heal(int.MaxValue));
            Assert.AreEqual(100, health.Current);
            Assert.AreEqual(2, changedEvents);

            // Negative control: dead Health never revives via Heal
            Assert.IsTrue(health.TakeDamage(new DamageInfo(500, 1, 0f, 0f, false, _root)));
            Assert.IsFalse(health.IsAlive);
            changedEvents = 0;
            Assert.AreEqual(0, health.Heal(50));
            Assert.IsFalse(health.IsAlive);
            Assert.AreEqual(0, health.Current);
            Assert.AreEqual(0, changedEvents);
        }

        [Test]
        public void PlayerFlaskInventory_DrinkCycleRefillsUpgradeAndControls_WorkDeterministically()
        {
            Health health = _root.AddComponent<Health>();
            health.Initialize(100, 0f);

            var flasks = new PlayerFlaskInventory(health);
            Assert.AreEqual(2, flasks.MaxFlasks);
            Assert.AreEqual(2, flasks.CurrentFlasks);
            Assert.AreEqual(0.35f, PlayerFlaskInventory.DrinkDurationSeconds, 1e-5f);

            var changedLog = new List<(int current, int max)>();
            var feedbackLog = new List<string>();
            int completedCount = 0;
            int cancelledCount = 0;
            flasks.Changed += (cur, max) => changedLog.Add((cur, max));
            flasks.FeedbackShown += msg => feedbackLog.Add(msg);
            flasks.DrinkCompleted += () => completedCount++;
            flasks.DrinkCancelled += () => cancelledCount++;

            // Negative control: full HP blocks drink with "Đầy máu" and 0 charge loss
            Assert.IsFalse(flasks.TryStartDrink(isControlBlocked: false));
            Assert.AreEqual(2, flasks.CurrentFlasks);
            Assert.AreEqual(PlayerFlaskInventory.FullHealthMessage, flasks.LastFeedbackMessage);
            CollectionAssert.AreEqual(new[] { PlayerFlaskInventory.FullHealthMessage }, feedbackLog);

            // Negative control: control blocked ignores input with no waste
            Assert.IsTrue(health.TakeDamage(new DamageInfo(60, 1, 0f, 0f, false, _root)));
            Assert.IsFalse(flasks.TryStartDrink(isControlBlocked: true));
            Assert.IsFalse(flasks.IsDrinking);
            Assert.AreEqual(2, flasks.CurrentFlasks);

            // Positive control: 0.35s committed sip restores 100% HP and consumes 1 flask
            Assert.IsTrue(flasks.TryStartDrink(isControlBlocked: false));
            Assert.IsTrue(flasks.IsDrinking);
            Assert.IsFalse(flasks.TryStartDrink(isControlBlocked: false), "Duplicate start mid-sip must be ignored.");
            Assert.IsFalse(flasks.TickDrink(0.20f));
            Assert.IsTrue(flasks.IsDrinking);
            Assert.AreEqual(40, health.Current, "HP must not restore before 0.35s sip finishes.");
            Assert.AreEqual(2, flasks.CurrentFlasks, "Charge must not be spent before sip finishes.");

            Assert.IsTrue(flasks.TickDrink(0.15f));
            Assert.IsFalse(flasks.IsDrinking);
            Assert.AreEqual(100, health.Current);
            Assert.AreEqual(1, flasks.CurrentFlasks);
            Assert.AreEqual(1, completedCount);
            Assert.AreEqual((1, 2), changedLog[changedLog.Count - 1]);

            // Positive control: mid-sip CancelDrink preserves charge and avoids restoring HP
            Assert.IsTrue(health.TakeDamage(new DamageInfo(35, 1, 0f, 0f, false, _root)));
            Assert.IsTrue(flasks.TryStartDrink(isControlBlocked: false));
            Assert.IsFalse(flasks.TickDrink(0.10f));
            flasks.CancelDrink();
            Assert.IsFalse(flasks.IsDrinking);
            Assert.AreEqual(1, flasks.CurrentFlasks);
            Assert.AreEqual(65, health.Current);
            Assert.AreEqual(1, cancelledCount);

            // Spend last flask -> 0/2
            Assert.IsTrue(flasks.TryStartDrink(isControlBlocked: false));
            Assert.IsTrue(flasks.TickDrink(0.35f));
            Assert.AreEqual(0, flasks.CurrentFlasks);
            Assert.AreEqual(100, health.Current);

            // Negative control: 0 flasks blocks drink with "Hết bình máu"
            Assert.IsTrue(health.TakeDamage(new DamageInfo(20, 1, 0f, 0f, false, _root)));
            Assert.IsFalse(flasks.TryStartDrink(isControlBlocked: false));
            Assert.AreEqual(PlayerFlaskInventory.EmptyFlaskMessage, flasks.LastFeedbackMessage);

            // RefillCharges & RefillToFull + negative non-positive refills
            Assert.AreEqual(0, flasks.RefillCharges(0));
            Assert.AreEqual(0, flasks.RefillCharges(-2));
            Assert.AreEqual(1, flasks.RefillCharges(1));
            Assert.AreEqual(1, flasks.CurrentFlasks);
            Assert.AreEqual(1, flasks.RefillToFull());
            Assert.AreEqual(2, flasks.CurrentFlasks);
            Assert.AreEqual(0, flasks.RefillToFull(), "RefillToFull when full must return 0.");

            // UpgradeCapacityTo(3) sets MaxFlasks=3 AND fills CurrentFlasks=3 even when spent
            Assert.IsTrue(flasks.TryStartDrink(isControlBlocked: false));
            Assert.IsTrue(flasks.TickDrink(0.35f));
            Assert.AreEqual(1, flasks.CurrentFlasks);
            Assert.IsFalse(flasks.UpgradeCapacityTo(0), "Invalid 0 capacity must be rejected.");
            Assert.IsFalse(flasks.UpgradeCapacityTo(1), "Downgrade below current MaxFlasks must be rejected.");
            Assert.IsTrue(flasks.UpgradeCapacityTo(PlayerFlaskInventory.UpgradedMaxFlasks));
            Assert.AreEqual(3, flasks.MaxFlasks);
            Assert.AreEqual(3, flasks.CurrentFlasks);

            // RefillCharges clamps cleanly to upgraded MaxFlasks=3 (0/3 + 2 = 2/3; 2/3 + 2 = 3/3)
            flasks.RestoreProgress(new PlayerFlaskInventory.Progress(0, 3));
            Assert.AreEqual(2, flasks.RefillCharges(2));
            Assert.AreEqual(2, flasks.CurrentFlasks);
            Assert.AreEqual(1, flasks.RefillCharges(2));
            Assert.AreEqual(3, flasks.CurrentFlasks);

            // Negative control: RestoreProgress falls back to (2,2) when maxFlasks <= 0
            flasks.RestoreProgress(new PlayerFlaskInventory.Progress(0, 0));
            Assert.AreEqual(2, flasks.MaxFlasks);
            Assert.AreEqual(2, flasks.CurrentFlasks);

            // Negative control: dead Health blocks drink start
            Assert.IsTrue(health.TakeDamage(new DamageInfo(500, 1, 0f, 0f, false, _root)));
            Assert.IsFalse(flasks.TryStartDrink(isControlBlocked: false));
        }

        [Test]
        public void UseFlaskInputAction_ExistsInInputSystemJson_WithUniqueGuidsAndReaderTestSeam()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string fullPath = Path.Combine(projectRoot, InputActionsPath);
            Assert.IsTrue(File.Exists(fullPath), $"Missing input actions asset at {fullPath}");

            InputActionAssetJson asset = JsonUtility.FromJson<InputActionAssetJson>(File.ReadAllText(fullPath));
            Assert.IsNotNull(asset?.maps);

            InputMapJson playerMap = null;
            for (int i = 0; i < asset.maps.Length; i++)
            {
                if (string.Equals(asset.maps[i].name, "Player", StringComparison.Ordinal))
                {
                    playerMap = asset.maps[i];
                    break;
                }
            }
            Assert.IsNotNull(playerMap, "Missing Player map in InputSystem_Actions.inputactions.");

            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool foundUseFlaskAction = false;
            for (int i = 0; i < playerMap.actions.Length; i++)
            {
                InputActionJson act = playerMap.actions[i];
                Assert.IsFalse(string.IsNullOrEmpty(act.id));
                Assert.IsTrue(seenIds.Add(act.id), $"Duplicate action GUID {act.id} in Player map.");
                if (string.Equals(act.name, "UseFlask", StringComparison.Ordinal))
                {
                    foundUseFlaskAction = true;
                    Assert.AreEqual("Button", act.type);
                }
            }
            Assert.IsTrue(foundUseFlaskAction, "Missing UseFlask Button action in Player map.");

            var useFlaskPaths = new List<string>();
            for (int i = 0; i < playerMap.bindings.Length; i++)
            {
                InputBindingJson binding = playerMap.bindings[i];
                Assert.IsFalse(string.IsNullOrEmpty(binding.id));
                Assert.IsTrue(seenIds.Add(binding.id), $"Duplicate binding GUID {binding.id} in Player map.");
                if (string.Equals(binding.action, "UseFlask", StringComparison.Ordinal))
                {
                    useFlaskPaths.Add(binding.path);
                }
            }

            CollectionAssert.AreEquivalent(
                new[] { "<Keyboard>/f", "<Keyboard>/q", "<Gamepad>/leftShoulder" },
                useFlaskPaths);

            // PlayerInputReader test seam + Poll + OnDisable reset
            var readerGo = new GameObject("InputReaderTest");
            readerGo.transform.SetParent(_root.transform);
            PlayerInputReader reader = readerGo.AddComponent<PlayerInputReader>();
            Assert.IsFalse(reader.UseFlaskPressed);

            reader.SetUseFlaskPressedForTests(true);
            Assert.IsTrue(reader.UseFlaskPressed);
            reader.Poll();
            Assert.IsTrue(reader.UseFlaskPressed);

            InvokePrivateMethod(reader, "OnDisable");
            Assert.IsFalse(reader.UseFlaskPressed, "OnDisable must reset UseFlaskPressed.");
        }

        [Test]
        public void PlayerController_FlaskIntegration_SupportsRunProgressAudioCaptionsAndLockCancellation()
        {
            PlayerController controller = CreatePlayerControllerHarness(out PlayerInputReader input, out Health health);
            Assert.IsNotNull(controller.Flasks);
            Assert.AreEqual(2, controller.Flasks.CurrentFlasks);
            Assert.AreEqual(2, controller.Flasks.MaxFlasks);

            // Backward-compatible 2-arg RunProgress defaults flasks to (2,2)
            var legacyProgress = new PlayerController.RunProgress(
                new PlayerRunStats.Progress(1, 0, 1, 70),
                new PlayerWeaponLoadout.Progress(true, true, PlayerWeaponSlot.Bow));
            Assert.AreEqual(2, legacyProgress.Flasks.CurrentFlasks);
            Assert.AreEqual(2, legacyProgress.Flasks.MaxFlasks);

            // 3-arg RunProgress preserves upgraded flask state (1/3) through RunSession continuation
            var upgradedProgress = new PlayerController.RunProgress(
                new PlayerRunStats.Progress(1, 0, 1, 65),
                new PlayerWeaponLoadout.Progress(true, true, PlayerWeaponSlot.Sword),
                new PlayerFlaskInventory.Progress(1, 3));
            controller.RestoreRunProgress(upgradedProgress);
            Assert.AreEqual(1, controller.Flasks.CurrentFlasks);
            Assert.AreEqual(3, controller.Flasks.MaxFlasks);
            Assert.AreEqual(65, health.Current);

            PlayerController.RunProgress captured = controller.CaptureRunProgress();
            Assert.AreEqual(1, captured.Flasks.CurrentFlasks);
            Assert.AreEqual(3, captured.Flasks.MaxFlasks);

            Assert.IsTrue(RunSession.TryAdvanceStage(RunSession.FirstStagePath, RunSession.FirstStagePath, captured));
            RunSession.StageContinuationPayload? payload = RunSession.TakeContinuationPayload(RunSession.SecondStagePath);
            Assert.IsTrue(payload.HasValue);
            Assert.AreEqual(1, payload.Value.Progress.Flasks.CurrentFlasks);
            Assert.AreEqual(3, payload.Value.Progress.Flasks.MaxFlasks);

            // Listen to closed caption event for FlaskDrink
            var captions = new List<AudioCaptionEvent>();
            AudioSettingsService.OnAudioCaptionEvent += evt => captions.Add(evt);

            // Press UseFlask via PlayerController.Update() when injured -> starts drink, completes on 0.35s tick
            input.SetUseFlaskPressedForTests(true);
            InvokePrivateMethod(controller, "Update");
            input.SetUseFlaskPressedForTests(false);
            Assert.IsTrue(controller.Flasks.IsDrinking, "UseFlaskPressed must start flask sip on Update.");
            Assert.AreEqual(65, health.Current);

            Assert.IsTrue(controller.Flasks.TickDrink(PlayerFlaskInventory.DrinkDurationSeconds));
            Assert.AreEqual(health.Max, health.Current);
            Assert.AreEqual(0, controller.Flasks.CurrentFlasks);
            Assert.AreEqual(1, captions.Count);
            Assert.AreEqual("sfx_player_flask_drink", captions[0].EventKey);
            Assert.AreEqual("[Uống bình máu]", captions[0].DisplayText);
            Assert.AreEqual(AudioBus.SfxGameplay, captions[0].Bus);
            Assert.AreEqual(AudioPriority.High, captions[0].Priority);
            Assert.IsNotNull(ProceduralSfxLibrary.GetClip(SfxId.FlaskDrink));

            // Negative controls: damage, scripted transition lock, choke, forced dive, death all cancel active drink
            controller.Flasks.RefillCharges(1);
            Assert.IsTrue(health.TakeDamage(new DamageInfo(30, 1, 0f, 0f, false, _root)));

            // OnDamaged cancels sip
            Assert.IsTrue(controller.Flasks.TryStartDrink(false));
            Assert.IsTrue(controller.Flasks.IsDrinking);
            Assert.IsTrue(health.TakeDamage(new DamageInfo(10, 1, 0f, 0f, false, _root)));
            Assert.IsFalse(controller.Flasks.IsDrinking, "Taking damage must cancel active flask drink.");
            Assert.AreEqual(1, controller.Flasks.CurrentFlasks);

            // EnterTransitionLock cancels sip and blocks new start
            Assert.IsTrue(controller.Flasks.TryStartDrink(false));
            controller.EnterTransitionLock();
            Assert.IsFalse(controller.Flasks.IsDrinking, "EnterTransitionLock must cancel active flask drink.");
            input.SetUseFlaskPressedForTests(true);
            InvokePrivateMethod(controller, "Update");
            input.SetUseFlaskPressedForTests(false);
            Assert.IsFalse(controller.Flasks.IsDrinking, "Scripted transition lock must block starting flask drink.");
            controller.RestorePlayerControlAndPhysics();

            // BeginChokeLock and BeginForcedDive cancel sip
            Assert.IsTrue(controller.Flasks.TryStartDrink(false));
            controller.BeginChokeLock(Vector2.zero, 1);
            Assert.IsFalse(controller.Flasks.IsDrinking, "BeginChokeLock must cancel active flask drink.");
            controller.EndChokeLock();

            Assert.IsTrue(controller.Flasks.TryStartDrink(false));
            controller.BeginForcedDive(16f, true);
            Assert.IsFalse(controller.Flasks.IsDrinking, "BeginForcedDive must cancel active flask drink.");
            controller.EndForcedDive();

            // Time.timeScale == 0f blocks starting drink in Update
            Time.timeScale = 0f;
            input.SetUseFlaskPressedForTests(true);
            InvokePrivateMethod(controller, "Update");
            input.SetUseFlaskPressedForTests(false);
            Assert.IsFalse(controller.Flasks.IsDrinking, "Paused Time.timeScale == 0 must block starting flask drink.");
            Time.timeScale = 1f;

            // OnDied cancels sip
            Assert.IsTrue(controller.Flasks.TryStartDrink(false));
            Assert.IsTrue(health.TakeDamage(new DamageInfo(999, 1, 0f, 0f, false, _root)));
            Assert.IsFalse(health.IsAlive);
            Assert.IsFalse(controller.Flasks.IsDrinking, "Death must cancel active flask drink.");
            Assert.AreEqual(1, captions.Count, "Cancelled drinks must not emit heal caption.");
        }

        private PlayerController CreatePlayerControllerHarness(out PlayerInputReader input, out Health health)
        {
            PlayerMovementConfig config = AssetDatabase.LoadAssetAtPath<PlayerMovementConfig>(MovementConfigPath);
            WeaponData swordData = AssetDatabase.LoadAssetAtPath<WeaponData>(SwordDataPath);
            BowWeaponData bowData = AssetDatabase.LoadAssetAtPath<BowWeaponData>(BowDataPath);
            RecoverableArrow arrowPrefab = AssetDatabase.LoadAssetAtPath<RecoverableArrow>(ArrowPrefabPath);
            RuntimeAnimatorController animController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(PlayerAnimatorPath);

            Assert.IsNotNull(config);
            Assert.IsNotNull(swordData);
            Assert.IsNotNull(bowData);
            Assert.IsNotNull(arrowPrefab);
            Assert.IsNotNull(animController);

            var playerGo = new GameObject("FlaskTestPlayer");
            playerGo.transform.SetParent(_root.transform);

            Rigidbody2D rb = playerGo.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.gravityScale = config.GravityScale;
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;

            BoxCollider2D col = playerGo.AddComponent<BoxCollider2D>();
            col.size = new Vector2(0.8f, 1.54f);
            col.edgeRadius = 0.03f;
            col.offset = new Vector2(0f, 0.8f);

            var visualGo = new GameObject("Visual");
            visualGo.transform.SetParent(playerGo.transform, false);
            SpriteRenderer sr = visualGo.AddComponent<SpriteRenderer>();
            Animator animator = visualGo.AddComponent<Animator>();
            animator.runtimeAnimatorController = animController;
            animator.Rebind();
            animator.Update(0f);

            PlayerAnimatorBridge animBridge = playerGo.AddComponent<PlayerAnimatorBridge>();
            SetPrivateField(animBridge, "_animator", animator);
            InvokePrivateMethod(animBridge, "Awake");

            input = playerGo.AddComponent<PlayerInputReader>();
            health = playerGo.AddComponent<Health>();
            health.Initialize(100, 0f);

            PlayerBow bow = playerGo.AddComponent<PlayerBow>();
            SetPrivateField(bow, "_data", bowData);
            SetPrivateField(bow, "_arrowPrefab", arrowPrefab);

            PlayerController controller = playerGo.AddComponent<PlayerController>();
            SetPrivateField(controller, "_config", config);
            SetPrivateField(controller, "_input", input);
            SetPrivateField(controller, "_animator", animBridge);
            SetPrivateField(controller, "_sprite", sr);
            SetPrivateField(controller, "_groundMask", (LayerMask)(1 << 6));
            SetPrivateField(controller, "_rollPassThroughMask", (LayerMask)(1 << 8));
            SetPrivateField(controller, "_climbableMask", (LayerMask)(1 << 10));
            SetPrivateField(controller, "_health", health);
            SetPrivateField(controller, "_weapon", swordData);
            SetPrivateField(controller, "_bow", bow);
            SetPrivateField(controller, "_attackTargets", (LayerMask)(1 << 8));
            SetPrivateField(controller, "_autoRespawn", false);

            InvokePrivateMethod(controller, "Awake");
            InvokePrivateMethod(controller, "Start");
            return controller;
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Missing private field {target.GetType().Name}.{fieldName}");
            field.SetValue(target, value);
        }

        private static void InvokePrivateMethod(object target, string methodName)
        {
            MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(method, $"Missing private method {target.GetType().Name}.{methodName}");
            method.Invoke(target, null);
        }
    }
}
