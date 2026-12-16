using System;
using System.Collections.Generic;
using System.Reflection;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.Player.StateMachine;
using DeadCells.RunFlow;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DeadCells.NhaGiamGiengChuong.Tests.Unit
{
    public sealed class PauseMenuTests
    {
        private const string InputActionsPath = "Assets/_Project/Settings/Input/InputSystem_Actions.inputactions";
        private readonly List<GameObject> _created = new();
        private readonly InputTestFixture _inputFixture = new();
        private bool _inputFixtureActive;
        private string _previousScene;

        private sealed class DummyPlayState : IPlayerState
        {
            public void Enter() { }
            public void Exit() { }
            public void Tick() { }
            public void FixedTick() { }
        }

        [SetUp]
        public void SetUp()
        {
            _previousScene = Assets.GeometryAuditHelper.CaptureCurrentScenePath();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            MenuPauseState.ResetForDomainReload();
            ResetMinimapStaticState();
            _inputFixture.Setup();
            _inputFixtureActive = true;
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
            MenuPauseState.ResetForDomainReload();
            ResetMinimapStaticState();
            RunSession.ClearContinuation();
            Wallet.Reset();
            AudioSettingsService.SetPauseDucked(false);
            Time.timeScale = 1f;
            if (_inputFixtureActive)
            {
                _inputFixture.TearDown();
                _inputFixtureActive = false;
            }
            Assets.GeometryAuditHelper.RestoreScene(_previousScene);
        }

        [Test]
        public void PauseMenu_RejectsToggleDuringIntroEndedAndScrollChoosing_AndPausesDuringPlaying()
        {
            var run = CreateFixture(out var player, out var stats, out var playerInput, out var panelRoot, out var menu, out var scrollPickup);

            // 1. Intro phase rejects pause toggle.
            Assert.AreEqual(LevelPhase.Intro, run.Phase);
            Assert.IsFalse(menu.TogglePause(), "[P4.2/Intro] Must reject pause during Intro.");
            Assert.IsFalse(menu.IsPaused);
            Assert.IsFalse(panelRoot.activeSelf);

            // 2. Playing phase + ScrollUpgradeMenu open (IsChoosing == true) rejects pause toggle.
            Assert.IsTrue(run.TickIntro(new DummyPlayState(), 0f));
            bool choiceOpened = (bool)typeof(PlayerRunStats)
                .GetMethod("TryBeginChoice", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(stats, new object[] { scrollPickup });
            Assert.IsTrue(choiceOpened);
            Assert.IsTrue(stats.IsChoosing);
            Assert.IsFalse(menu.TogglePause(), "[P4.2/ScrollChoosing] Must reject pause while picking scroll stat.");
            Assert.IsFalse(menu.IsPaused);
            Assert.IsFalse(panelRoot.activeSelf);

            // Cancel scroll choice so normal Playing pause becomes available.
            stats.CancelChoice();
            Assert.IsFalse(stats.IsChoosing);

            // 3. First TogglePause during Playing pauses cleanly.
            Assert.IsTrue(menu.TogglePause(), "[P4.2/PauseOpen] Must pause during Playing.");
            Assert.IsTrue(menu.IsPaused);
            Assert.IsTrue(panelRoot.activeSelf);
            Assert.AreEqual(0f, Time.timeScale, 0.0001f);
            Assert.IsFalse(playerInput.enabled, "[P4.2/PauseInputOff]");

            // 4. Second TogglePause resumes cleanly.
            Assert.IsTrue(menu.TogglePause(), "[P4.2/PauseClose] Must resume on second toggle.");
            Assert.IsFalse(menu.IsPaused);
            Assert.IsFalse(panelRoot.activeSelf);
            Assert.AreEqual(1f, Time.timeScale, 0.0001f);
            Assert.IsTrue(playerInput.enabled, "[P4.2/PauseInputOn]");

            // 5. Re-open pause then settle run -> auto-closes cleanly and rejects Ended toggles.
            Assert.IsTrue(menu.OpenPause());
            Assert.IsTrue(menu.IsPaused);
            Assert.IsTrue(run.RequestWin(10));
            Assert.IsTrue(run.ResolvePendingOutcome(11));
            Assert.AreEqual(LevelPhase.Ended, run.Phase);
            Assert.IsFalse(menu.IsPaused, "[P4.2/AutoCloseOnEnded]");
            Assert.IsFalse(panelRoot.activeSelf);
            Assert.AreEqual(1f, Time.timeScale, 0.0001f);
            Assert.IsFalse(menu.TogglePause(), "[P4.2/EndedReject]");
        }

        [Test]
        public void PauseMenu_RestartFromPause_UnpausesAndReloadsDuringPlaying_AndQuitInvokesHandler()
        {
            var run = CreateFixture(out _, out _, out _, out var panelRoot, out var menu, out _);
            int loadCalls = 0;
            int replayEvents = 0;
            run.ReplayLoader = () =>
            {
                loadCalls++;
                return true;
            };
            run.ReplayRequested += () => replayEvents++;

            // Rejected during Intro.
            Assert.IsFalse(run.TryRestartFromPause(), "[P4.2/RestartIntroReject]");
            Assert.IsFalse(menu.RestartRun(), "[P4.2/MenuRestartIntroReject]");
            Assert.AreEqual(0, loadCalls);

            // Enter Playing and pause.
            Assert.IsTrue(run.TickIntro(new DummyPlayState(), 0f));
            Assert.IsTrue(menu.TogglePause(), "[P4.2/PauseBeforeRestart]");
            Assert.IsTrue(menu.IsPaused);
            Assert.AreEqual(0f, Time.timeScale, 0.0001f);

            // RestartRun unpauses, restores Time.timeScale, and enters Reloading via TryRestartFromPause.
            Assert.IsTrue(menu.RestartRun(), "[P4.2/RestartRun]");
            Assert.IsFalse(menu.IsPaused);
            Assert.IsFalse(panelRoot.activeSelf);
            Assert.AreEqual(1f, Time.timeScale, 0.0001f);
            Assert.AreEqual(LevelPhase.Reloading, run.Phase);
            Assert.AreEqual(1, loadCalls);
            Assert.AreEqual(1, replayEvents);

            // Repeated restart rejected while Reloading.
            Assert.IsFalse(run.TryRestartFromPause(), "[P4.2/ReloadingReject]");
            Assert.AreEqual(1, loadCalls);

            // QuitGame invokes injected QuitHandler.
            bool quitInvoked = false;
            menu.QuitHandler = () => quitInvoked = true;
            menu.QuitGame();
            Assert.IsTrue(quitInvoked, "[P4.2/QuitHandler]");
        }

        private LevelRunController CreateFixture(
            out PlayerController player,
            out PlayerRunStats stats,
            out PlayerInputReader playerInput,
            out GameObject panelRoot,
            out PauseMenuController menu,
            out PowerScrollPickup scrollPickup)
        {
            var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);
            Assert.IsNotNull(actions, "Missing InputActionAsset at " + InputActionsPath);

            var playerGo = Track(new GameObject("Player"));
            playerGo.SetActive(false);
            var rb = playerGo.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            playerGo.AddComponent<BoxCollider2D>();
            var health = playerGo.AddComponent<Health>();
            health.Initialize(100, 0f);
            playerInput = playerGo.AddComponent<PlayerInputReader>();
            SetObjectProperty(playerInput, "_actions", actions);
            player = playerGo.AddComponent<PlayerController>();
            playerGo.SetActive(true);

            stats = new PlayerRunStats(health);
            stats.ChoiceOpened += _ => { };
            typeof(PlayerController)
                .GetProperty("RunStats", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(player, stats);

            var hitStop = Track(new GameObject("HitStop")).AddComponent<HitStop>();

            var runGo = Track(new GameObject("LevelRunController"));
            var run = runGo.AddComponent<LevelRunController>();
            run.Configure(player, health, playerInput, null, hitStop);

            var scrollGo = Track(new GameObject("ScrollPickup"));
            var iconGo = Track(new GameObject("Icon"));
            iconGo.transform.SetParent(scrollGo.transform, false);
            var promptGo = Track(new GameObject("Prompt"));
            promptGo.transform.SetParent(scrollGo.transform, false);
            scrollPickup = scrollGo.AddComponent<PowerScrollPickup>();
            SetObjectProperty(scrollPickup, "_icon", iconGo.transform);
            SetObjectProperty(scrollPickup, "_prompt", promptGo);

            var menuRoot = Track(new GameObject("PauseMenu"));
            panelRoot = Track(new GameObject("PanelRoot"));
            panelRoot.transform.SetParent(menuRoot.transform, false);
            panelRoot.SetActive(false);

            var resumeBtn = CreateButton(panelRoot.transform, "ResumeButton");
            var restartBtn = CreateButton(panelRoot.transform, "RestartButton");
            var quitBtn = CreateButton(panelRoot.transform, "QuitButton");

            menu = menuRoot.AddComponent<PauseMenuController>();
            menu.Configure(run, player, playerInput, hitStop, panelRoot, resumeBtn, restartBtn, quitBtn);
            return run;
        }

        private Button CreateButton(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            return go.GetComponent<Button>();
        }

        private static void SetObjectProperty(Object target, string propName, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(propName);
            if (prop != null)
            {
                prop.objectReferenceValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        [Test]
        public void HitStop_MenuPause_IsReferenceCounted_AndPreservesRemainingFreezeAndSlow()
        {
            var hitStop = Track(new GameObject("HitStop")).AddComponent<HitStop>();
            Assert.IsFalse(hitStop.IsMenuPaused);

            // Two menu callers acquire pause -> releasing one keeps Time.timeScale == 0f.
            hitStop.SetMenuPaused(true);
            hitStop.SetMenuPaused(true);
            Assert.IsTrue(hitStop.IsMenuPaused);
            Assert.AreEqual(0f, Time.timeScale, 0.0001f);

            hitStop.SetMenuPaused(false);
            Assert.IsTrue(hitStop.IsMenuPaused);
            Assert.AreEqual(0f, Time.timeScale, 0.0001f);

            hitStop.SetMenuPaused(false);
            Assert.IsFalse(hitStop.IsMenuPaused);
            Assert.AreEqual(1f, Time.timeScale, 0.0001f);

            // Extra release clamps at zero without error.
            hitStop.SetMenuPaused(false);
            Assert.IsFalse(hitStop.IsMenuPaused);
            Assert.AreEqual(1f, Time.timeScale, 0.0001f);

            // Active Trigger freeze survives menu pause + release, and Slow starts after _resumeAt.
            hitStop.Trigger(0.5f);
            float resumeAt = GetPrivateField<float>(hitStop, "_resumeAt");
            hitStop.Slow(0.25f, 0.35f);
            float slowUntil = GetPrivateField<float>(hitStop, "_slowUntil");
            Assert.GreaterOrEqual(slowUntil, resumeAt + 0.25f - 0.001f,
                "Slow window must start after active Trigger freeze ends.");

            hitStop.SetMenuPaused(true);
            Assert.IsTrue(hitStop.IsMenuPaused);
            Assert.AreEqual(0f, Time.timeScale, 0.0001f);

            hitStop.SetMenuPaused(false);
            Assert.IsFalse(hitStop.IsMenuPaused);
            Assert.AreEqual(0f, Time.timeScale, 0.0001f, "Remaining Trigger freeze must remain active after menu resume.");

            // Once Trigger expires, Slow takes effect at 0.35f; once Slow expires, Time.timeScale returns to 1f.
            SetPrivateField(hitStop, "_resumeAt", Time.unscaledTime - 0.01f);
            InvokeMethod(hitStop, "Update");
            Assert.AreEqual(0.35f, Time.timeScale, 0.0001f);

            SetPrivateField(hitStop, "_slowUntil", Time.unscaledTime - 0.01f);
            InvokeMethod(hitStop, "Update");
            Assert.AreEqual(1f, Time.timeScale, 0.0001f);
        }

        [Test]
        public void MinimapAndPause_EscapeClosesFullMapOnly_AndRestoresPlayerInputWithoutOpeningPause()
        {
            var run = CreateFixture(out var player, out _, out var playerInput, out var panelRoot, out var menu, out _);
            var hitStop = Object.FindAnyObjectByType<HitStop>();
            Assert.IsNotNull(hitStop);
            Assert.IsTrue(run.TickIntro(new DummyPlayState(), 0f));

            var minimapGo = Track(new GameObject("MinimapHud"));
            var minimap = minimapGo.AddComponent<MinimapHud>();
            InvokeMethod(minimap, "OnEnable");
            InvokeMethod(minimap, "Start");
            Assert.AreSame(minimap, MinimapHud.Active);

            // Full Map can open during an active combat HitStop freeze and acquires its own pause + input lock.
            hitStop.Trigger(10f);
            Assert.AreEqual(0f, Time.timeScale, 0.0001f);

            minimap.ToggleFullMap();
            Assert.IsTrue(minimap.IsFullMapOpen);
            Assert.IsTrue(MinimapHud.IsAnyFullMapOpen);
            Assert.IsTrue(hitStop.IsMenuPaused);
            Assert.IsFalse(playerInput.enabled);

            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                // Order A: MinimapHud processes Esc first -> closes Full Map, stamps LastEscapeCloseFrame, blocks Pause.
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
                InputSystem.Update();
                InvokeMethod(minimap, "Update");

                Assert.IsFalse(minimap.IsFullMapOpen);
                Assert.IsFalse(MinimapHud.IsAnyFullMapOpen);
                Assert.AreEqual(Time.frameCount, MinimapHud.LastEscapeCloseFrame);
                Assert.IsFalse(hitStop.IsMenuPaused);
                Assert.IsTrue(playerInput.enabled, "Closing Full Map must restore PlayerInputReader even during combat HitStop.");
                Assert.AreEqual(0f, Time.timeScale, 0.0001f, "Remaining HitStop freeze must be preserved.");

                Assert.IsFalse(menu.HandlePauseInput(true));
                Assert.IsFalse(menu.IsPaused);
                Assert.IsFalse(panelRoot.activeSelf);

                // Clear HitStop freeze and test Order B: PauseMenuController processes Esc before MinimapHud.
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
                SetPrivateField(hitStop, "_resumeAt", -1f);
                InvokeMethod(hitStop, "Update");
                Assert.AreEqual(1f, Time.timeScale, 0.0001f);

                minimap.ToggleFullMap();
                Assert.IsTrue(minimap.IsFullMapOpen);
                Assert.IsFalse(menu.HandlePauseInput(true));
                Assert.IsFalse(minimap.IsFullMapOpen);
                Assert.IsFalse(menu.IsPaused);
                Assert.IsTrue(playerInput.enabled);
                Assert.AreEqual(1f, Time.timeScale, 0.0001f);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }

            // Full Map cannot open while PauseMenuController is paused.
            Assert.IsTrue(menu.OpenPause());
            minimap.ToggleFullMap();
            Assert.IsFalse(minimap.IsFullMapOpen);
            Assert.IsTrue(menu.Resume());

            // Full Map cannot open while player is disabled, and auto-closes without re-enabling input.
            minimap.ToggleFullMap();
            Assert.IsTrue(minimap.IsFullMapOpen);
            Assert.IsFalse(playerInput.enabled);
            player.enabled = false;
            InvokeMethod(minimap, "Update");
            Assert.IsFalse(minimap.IsFullMapOpen);
            Assert.IsFalse(playerInput.enabled);
            minimap.ToggleFullMap();
            Assert.IsFalse(minimap.IsFullMapOpen);
        }

        [Test]
        public void MinimapAndPause_GamepadStartClosesFullMapOnly_AndRestoresHitStopWithoutOpeningPause()
        {
            var run = CreateFixture(out _, out _, out var playerInput, out var panelRoot, out var menu, out _);
            var hitStop = Object.FindAnyObjectByType<HitStop>();
            Assert.IsNotNull(hitStop);
            Assert.IsTrue(run.TickIntro(new DummyPlayState(), 0f));

            var minimapGo = Track(new GameObject("MinimapHud"));
            var minimap = minimapGo.AddComponent<MinimapHud>();
            InvokeMethod(minimap, "OnEnable");
            InvokeMethod(minimap, "Start");
            Assert.AreSame(minimap, MinimapHud.Active);

            var gamepad = InputSystem.AddDevice<Gamepad>();
            try
            {
                // Order A: MinimapHud processes Gamepad Start first -> closes Full Map, stamps LastEscapeCloseFrame, blocks Pause.
                minimap.ToggleFullMap();
                Assert.IsTrue(minimap.IsFullMapOpen);
                Assert.IsTrue(MinimapHud.IsAnyFullMapOpen);
                Assert.IsTrue(hitStop.IsMenuPaused);
                Assert.AreEqual(0f, Time.timeScale, 0.0001f);
                Assert.IsFalse(playerInput.enabled);

                InputSystem.QueueStateEvent(gamepad, new GamepadState(GamepadButton.Start));
                InputSystem.Update();
                InvokeMethod(minimap, "Update");

                Assert.IsFalse(minimap.IsFullMapOpen);
                Assert.IsFalse(MinimapHud.IsAnyFullMapOpen);
                Assert.AreEqual(Time.frameCount, MinimapHud.LastEscapeCloseFrame);
                Assert.IsFalse(hitStop.IsMenuPaused, "Closing Full Map via Gamepad Start must release HitStop menu pause.");
                Assert.AreEqual(1f, Time.timeScale, 0.0001f);
                Assert.IsTrue(playerInput.enabled);

                Assert.IsFalse(menu.HandlePauseInput(false), "Same-frame Pause input after Full Map Start close must not open Pause.");
                Assert.IsFalse(menu.IsPaused);
                Assert.IsFalse(panelRoot.activeSelf);
                Assert.IsFalse(hitStop.IsMenuPaused);
                Assert.AreEqual(1f, Time.timeScale, 0.0001f);

                // Order B: PauseMenuController processes Gamepad Start (HandlePauseInput(false)) before MinimapHud.
                InputSystem.QueueStateEvent(gamepad, new GamepadState());
                InputSystem.Update();

                minimap.ToggleFullMap();
                Assert.IsTrue(minimap.IsFullMapOpen);
                Assert.IsTrue(hitStop.IsMenuPaused);
                Assert.AreEqual(0f, Time.timeScale, 0.0001f);

                Assert.IsFalse(menu.HandlePauseInput(false), "Gamepad Start while Full Map is open must close Full Map instead of opening Pause.");
                Assert.IsFalse(minimap.IsFullMapOpen);
                Assert.IsFalse(MinimapHud.IsAnyFullMapOpen);
                Assert.IsFalse(menu.IsPaused);
                Assert.IsFalse(panelRoot.activeSelf);
                Assert.IsFalse(hitStop.IsMenuPaused, "HitStop menu pause ref-count must return to 0 without stacking.");
                Assert.AreEqual(1f, Time.timeScale, 0.0001f);
                Assert.IsTrue(playerInput.enabled);

                InvokeMethod(minimap, "Update");
                Assert.IsFalse(minimap.IsFullMapOpen);
                Assert.IsFalse(menu.IsPaused);
                Assert.IsFalse(hitStop.IsMenuPaused);
                Assert.AreEqual(1f, Time.timeScale, 0.0001f);
            }
            finally
            {
                InputSystem.RemoveDevice(gamepad);
            }
        }

        [Test]
        public void PlayerController_SkipsInputPollingWhenInputReaderDisabled()
        {
            var floor = Track(new GameObject("Floor_PauseMenu_Test"));
            floor.layer = Assets.GeometryAuditHelper.LayerGround;
            var floorCol = floor.AddComponent<BoxCollider2D>();
            floorCol.offset = new Vector2(0f, -0.5f);
            floorCol.size = new Vector2(20f, 1f);

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Features/Player/Prefabs/Player.prefab");
            Assert.IsNotNull(prefab, "Missing Player.prefab");
            var playerGo = Track((GameObject)PrefabUtility.InstantiatePrefab(prefab));
            playerGo.transform.position = Vector3.zero;
            Physics2D.SyncTransforms();

            var player = playerGo.GetComponent<PlayerController>();
            var health = playerGo.GetComponent<Health>();
            var input = playerGo.GetComponent<PlayerInputReader>();
            var animBridge = playerGo.GetComponentInChildren<PlayerAnimatorBridge>(true);

            InvokeMethod(health, "Awake");
            if (animBridge != null)
                InvokeMethod(animBridge, "Awake");
            InvokeMethod(input, "Awake");
            InvokeMethod(input, "OnEnable");
            InvokeMethod(player, "Awake");
            InvokeMethod(player, "Start");

            var machine = GetPrivateField<PlayerStateMachine>(player, "_machine");
            machine.ForceChangeState(machine.Idle);

            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.C, Key.D));
                InputSystem.Update();
                InvokeMethod(player, "Update");

                Assert.AreSame(machine.Crouch, player.CurrentState, "Holding crouch on ground must enter Crouch state.");
                Assert.IsTrue(input.CrouchHeld);
                Assert.Greater(input.MoveX, 0.5f);

                // Disabling PlayerInputReader clears latched values and skips Update polling so player stays crouched.
                input.enabled = false;
                InvokeMethod(input, "OnDisable");
                Assert.AreEqual(0f, input.MoveX, 0.0001f);
                Assert.IsFalse(input.CrouchHeld);

                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
                InvokeMethod(player, "Update");
                Assert.AreSame(machine.Crouch, player.CurrentState,
                    "Disabling PlayerInputReader must keep player crouched instead of polling zeroes.");

                // Re-enabling PlayerInputReader with keys released lets PlayerController resume polling and stand up.
                input.enabled = true;
                InvokeMethod(input, "OnEnable");
                InvokeMethod(player, "Update");
                Assert.AreSame(machine.Idle, player.CurrentState,
                    "Re-enabling PlayerInputReader without held crouch keys must restore Idle.");
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }
        }

        [Test]
        public void ScrollUpgradeMenu_HandlesNullPlayer_AndSynchronizesInputLock()
        {
            var run = CreateFixture(out var player, out var stats, out var playerInput, out _, out _, out var scrollPickup);
            var health = player.GetComponent<Health>();
            SetObjectProperty(player, "_health", health);
            var hitStop = Object.FindAnyObjectByType<HitStop>();
            Assert.IsTrue(run.TickIntro(new DummyPlayState(), 0f));

            // Null _player on OnEnable/Start must not throw.
            var uninitializedMenuGo = Track(new GameObject("ScrollMenu_NullPlayer"));
            var uninitializedMenu = uninitializedMenuGo.AddComponent<ScrollUpgradeMenu>();
            Assert.DoesNotThrow(() =>
            {
                InvokeMethod(uninitializedMenu, "OnEnable");
                InvokeMethod(uninitializedMenu, "Start");
            });

            var scrollMenuGo = Track(new GameObject("ScrollMenu"));
            var panel = Track(new GameObject("ScrollPanel"));
            panel.transform.SetParent(scrollMenuGo.transform, false);
            panel.SetActive(false);

            var optGo = Track(new GameObject("Option_Brutality", typeof(RectTransform), typeof(Image), typeof(Button)));
            optGo.transform.SetParent(panel.transform, false);
            var previewText = Track(new GameObject("Preview", typeof(RectTransform), typeof(Text))).GetComponent<Text>();
            previewText.transform.SetParent(optGo.transform, false);
            var levelText = Track(new GameObject("Level", typeof(RectTransform), typeof(Text))).GetComponent<Text>();
            levelText.transform.SetParent(optGo.transform, false);
            var option = optGo.AddComponent<StatUpgradeOption>();
            SetPrivateField(option, "_stat", CombatStat.Brutality);
            SetObjectProperty(option, "_button", optGo.GetComponent<Button>());
            SetObjectProperty(option, "_preview", previewText);
            SetObjectProperty(option, "_hudLevel", levelText);

            var scrollMenu = scrollMenuGo.AddComponent<ScrollUpgradeMenu>();
            SetObjectProperty(scrollMenu, "_player", player);
            SetObjectProperty(scrollMenu, "_gameplayTime", hitStop);
            SetObjectProperty(scrollMenu, "_panel", panel);
            SetPrivateField(scrollMenu, "_options", new[] { option });
            InvokeMethod(scrollMenu, "Start");

            bool opened = (bool)typeof(PlayerRunStats)
                .GetMethod("TryBeginChoice", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(stats, new object[] { scrollPickup });
            Assert.IsTrue(opened);
            Assert.IsTrue(hitStop.IsMenuPaused);
            Assert.IsFalse(playerInput.enabled, "ScrollUpgradeMenu.Open must disable PlayerInputReader.");

            // Normal choice release restores PlayerInputReader when no other pause ref is held.
            scrollMenu.ChooseBrutality();
            Assert.IsFalse(hitStop.IsMenuPaused);
            Assert.IsTrue(playerInput.enabled, "ScrollUpgradeMenu.Close must restore PlayerInputReader when unblocked.");

            // Re-open with a second scroll while another pause ref is held -> ChooseBrutality must NOT re-enable input early.
            var scrollGo2 = Track(new GameObject("ScrollPickup2"));
            var iconGo2 = Track(new GameObject("Icon2"));
            iconGo2.transform.SetParent(scrollGo2.transform, false);
            var promptGo2 = Track(new GameObject("Prompt2"));
            promptGo2.transform.SetParent(scrollGo2.transform, false);
            var scrollPickup2 = scrollGo2.AddComponent<PowerScrollPickup>();
            SetObjectProperty(scrollPickup2, "_icon", iconGo2.transform);
            SetObjectProperty(scrollPickup2, "_prompt", promptGo2);

            bool opened2 = (bool)typeof(PlayerRunStats)
                .GetMethod("TryBeginChoice", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(stats, new object[] { scrollPickup2 });
            Assert.IsTrue(opened2);
            Assert.IsFalse(playerInput.enabled);
            hitStop.SetMenuPaused(true);
            scrollMenu.ChooseBrutality();
            Assert.IsTrue(hitStop.IsMenuPaused);
            Assert.IsFalse(playerInput.enabled, "PlayerInputReader must remain disabled while another pause ref is held.");
            hitStop.SetMenuPaused(false);
            Assert.IsFalse(hitStop.IsMenuPaused);
        }

        [Test]
        public void PauseMenu_RunSessionRestartStage_PreservesCarriedStageEntryProgressWithFullVitals_WhileRestartFullRunClearsIt()
        {
            RunSession.ClearContinuation();
            Wallet.Reset();
            Wallet.AddGold(275);
            Wallet.AddGems(9);

            // 1. Player enters DeathArena carrying Room S 3/3 Flask upgrade, Sword + Bow, scrolls, and damaged HP/spent flasks.
            var carriedEntryProgress = new PlayerController.RunProgress(
                new PlayerRunStats.Progress(brutality: 3, tactics: 2, survival: 1, currentHealth: 42),
                new PlayerWeaponLoadout.Progress(hasSword: true, hasBow: true, equipped: PlayerWeaponSlot.Bow),
                new PlayerFlaskInventory.Progress(currentFlasks: 1, maxFlasks: PlayerFlaskInventory.UpgradedMaxFlasks));

            Assert.IsTrue(RunSession.TryAdvanceStage(
                RunSession.SecondStagePath,
                RunSession.FirstStagePath,
                carriedEntryProgress,
                "EnterDeathArena"));

            var player = CreateInitializedPlayerForRunSession(out var health, out var input);
            var hitStop = Track(new GameObject("HitStop_StageRetry")).AddComponent<HitStop>();

            var runGo = Track(new GameObject("RunSession_DeathArena"));
            var runSession = runGo.AddComponent<RunSession>();
            SetPrivateField(runSession, "_playerHealth", health);
            runSession.InitializeForScene(RunSession.ThirdStagePath);
            InvokeMethod(runSession, "Start");

            int stageEntryMaxHealth = health.Max;
            Assert.Greater(stageEntryMaxHealth, 100);
            Assert.AreEqual(42, health.Current);
            Assert.AreEqual(1, player.Flasks.CurrentFlasks);
            Assert.AreEqual(PlayerFlaskInventory.UpgradedMaxFlasks, player.Flasks.MaxFlasks);
            Assert.AreEqual(4, player.RunStats.Level(CombatStat.Brutality));
            Assert.AreEqual(3, player.RunStats.Level(CombatStat.Tactics));
            Assert.AreEqual(2, player.RunStats.Level(CombatStat.Survival));
            Assert.IsTrue(player.Weapons.Owns(PlayerWeaponSlot.Sword));
            Assert.IsTrue(player.Weapons.Owns(PlayerWeaponSlot.Bow));
            Assert.AreEqual(PlayerWeaponSlot.Bow, player.Weapons.Equipped);
            Assert.AreEqual(RunSession.FirstStagePath, runSession.RunOriginScenePath);
            Assert.IsTrue(runSession.ContinuedFromFirstStage);
            Assert.IsTrue(runSession.HasStageEntryContinuation);

            // 2. Mid-stage mutations (taking damage, spending flasks, spending gold) must NOT corrupt stage-entry snapshot
            // or trigger false gold pickup events when clicking "Chơi lại màn này".
            Assert.IsTrue(health.TakeDamage(new DamageInfo(20, -1, 0f, 0f, false, null, false, false, true, true)));
            Assert.IsTrue(player.Flasks.TryStartDrink(isControlBlocked: false));
            Assert.IsTrue(player.Flasks.TickDrink(PlayerFlaskInventory.DrinkDurationSeconds));
            Assert.AreEqual(0, player.Flasks.CurrentFlasks);
            Assert.IsTrue(Wallet.TrySpendGold(120));
            Assert.AreEqual(155, Wallet.Gold);

            var menuGo = Track(new GameObject("PauseMenu_DeathArena"));
            var menu = menuGo.AddComponent<PauseMenuController>();
            menu.ConfigureForRunSession(runSession, player, input, hitStop);
            // Re-configuring must clean up the prior runtime Canvas instead of leaking duplicates.
            menu.ConfigureForRunSession(runSession, player, input, hitStop);
            Assert.AreEqual(1, menuGo.GetComponentsInChildren<Canvas>(true).Length,
                "Repeated ConfigureForRunSession must not leak duplicate RunPauseCanvas instances.");

            int loadedSceneIndex = int.MinValue;
            menu.SceneLoader = idx =>
            {
                loadedSceneIndex = idx;
                return true;
            };

            // 3. "Chơi lại màn này" (RestartRun) keeps input disabled, does NOT mutate dying-scene Wallet prematurely,
            // and restores stage-entry Gold/Gems + FULL HP + FULL 3/3 Flasks cleanly upon reloaded scene InitializeForScene.
            int prematureWalletEvents = 0;
            Action<int, int> walletWatcher = (_, _) => prematureWalletEvents++;
            Wallet.Changed += walletWatcher;
            try
            {
                Assert.IsTrue(menu.OpenPause());
                Assert.IsFalse(input.enabled);
                Assert.IsTrue(menu.RestartRun());
                Assert.IsFalse(menu.IsPaused);
                Assert.IsFalse(input.enabled, "PlayerInputReader must remain disabled while scene reload is in flight.");
                Assert.AreEqual(menuGo.scene.buildIndex, loadedSceneIndex);
                Assert.AreEqual(0, prematureWalletEvents,
                    "RestartRun must defer Wallet restoration to the reloaded scene's InitializeForScene so spent-gold refunds never trigger false pickup feedback.");
            }
            finally
            {
                Wallet.Changed -= walletWatcher;
            }

            // Even if a stray coin pickup lands before the old scene finishes unloading, reloaded InitializeForScene restores exact stage-entry currency.
            Wallet.AddGold(500);

            // Simulate reloaded DeathArena claiming the pending retry continuation & restoring the player.
            var reloadedPlayer = CreateInitializedPlayerForRunSession(out var reloadedHealth, out var reloadedInput);
            var reloadedRun = Track(new GameObject("RunSession_DeathArena_Reloaded")).AddComponent<RunSession>();
            SetPrivateField(reloadedRun, "_playerHealth", reloadedHealth);
            reloadedRun.InitializeForScene(RunSession.ThirdStagePath);
            InvokeMethod(reloadedRun, "Start");

            Assert.AreEqual(275, Wallet.Gold, "Reloaded stage retry must restore exact stage-entry Gold without mid-stage or async-load farming.");
            Assert.AreEqual(9, Wallet.Gems, "Reloaded stage retry must restore exact stage-entry Gems.");
            Assert.AreEqual(stageEntryMaxHealth, reloadedHealth.Max);
            Assert.AreEqual(stageEntryMaxHealth, reloadedHealth.Current, "Stage retry must restore full HP.");
            Assert.AreEqual(PlayerFlaskInventory.UpgradedMaxFlasks, reloadedPlayer.Flasks.MaxFlasks,
                "Stage retry must preserve Room S 3/3 Flask upgrade.");
            Assert.AreEqual(PlayerFlaskInventory.UpgradedMaxFlasks, reloadedPlayer.Flasks.CurrentFlasks,
                "Stage retry must refill Flasks to full upgraded capacity.");
            Assert.AreEqual(4, reloadedPlayer.RunStats.Level(CombatStat.Brutality));
            Assert.AreEqual(3, reloadedPlayer.RunStats.Level(CombatStat.Tactics));
            Assert.AreEqual(2, reloadedPlayer.RunStats.Level(CombatStat.Survival));
            Assert.IsTrue(reloadedPlayer.Weapons.Owns(PlayerWeaponSlot.Sword));
            Assert.IsTrue(reloadedPlayer.Weapons.Owns(PlayerWeaponSlot.Bow));
            Assert.AreEqual(PlayerWeaponSlot.Bow, reloadedPlayer.Weapons.Equipped);
            Assert.AreEqual(RunSession.FirstStagePath, reloadedRun.RunOriginScenePath);
            Assert.IsTrue(reloadedRun.ContinuedFromFirstStage);
            Assert.IsNull(reloadedRun.IncomingArrivalCinematicId,
                "Stage retry should skip the prior-stage arrival drop-in cinematic.");
            Assert.IsTrue(reloadedRun.HasStageEntryContinuation,
                "Repeated stage retries must keep stage-entry continuation available.");

            // 4. Failed scene load while paused must keep pause menu open, input disabled, wallet intact, and clear pending continuation.
            Wallet.AddGold(120);
            var reloadedMenu = Track(new GameObject("PauseMenu_Reloaded")).AddComponent<PauseMenuController>();
            reloadedMenu.ConfigureForRunSession(reloadedRun, reloadedPlayer, reloadedInput, hitStop);
            Assert.IsTrue(reloadedMenu.OpenPause());
            reloadedMenu.SceneLoader = _ => false;
            Assert.IsFalse(reloadedMenu.RestartRun());
            Assert.IsTrue(reloadedMenu.IsPaused, "Failed RestartRun load must keep the pause menu open.");
            Assert.IsFalse(reloadedInput.enabled, "Failed RestartRun load must keep PlayerInputReader disabled while paused.");
            Assert.IsNull(RunSession.TakeContinuationPayload(RunSession.ThirdStagePath),
                "Failed RestartRun load must not leave a stale pending continuation.");
            Assert.AreEqual(275 + 120, Wallet.Gold, "Failed RestartRun load must preserve current Wallet.");
            Assert.IsTrue(reloadedMenu.CanPause, "Failed RestartRun load must not leave _isReloadingScene stuck.");
            Assert.IsTrue(reloadedMenu.Resume());

            // 5. "Chơi lại từ đầu" (RestartFullRun) MUST clear continuation and target Stage 1 build index.
            int fullRestartTarget = int.MinValue;
            reloadedMenu.SceneLoader = idx =>
            {
                fullRestartTarget = idx;
                return true;
            };
            Assert.IsTrue(reloadedMenu.RestartFullRun());
            Assert.AreEqual(SceneUtility.GetBuildIndexByScenePath(RunSession.FirstStagePath), fullRestartTarget);
            Assert.IsNull(RunSession.TakeContinuationPayload(RunSession.ThirdStagePath),
                "RestartFullRun must clear continuation so Stage 1 starts fresh.");
            Assert.IsNull(RunSession.TakeContinuationPayload(RunSession.FirstStagePath));

            // 6. Direct-launch stage without incoming continuation clears continuation cleanly on RestartRun.
            var directPlayer = CreateInitializedPlayerForRunSession(out var directHealth, out var directInput);
            var directRun = Track(new GameObject("RunSession_Direct")).AddComponent<RunSession>();
            SetPrivateField(directRun, "_playerHealth", directHealth);
            directRun.InitializeForScene(RunSession.SecondStagePath);
            InvokeMethod(directRun, "Start");
            Assert.IsFalse(directRun.HasStageEntryContinuation);

            var directMenu = Track(new GameObject("PauseMenu_Direct")).AddComponent<PauseMenuController>();
            directMenu.ConfigureForRunSession(directRun, directPlayer, directInput, hitStop);
            int directLoaded = int.MinValue;
            directMenu.SceneLoader = idx =>
            {
                directLoaded = idx;
                return true;
            };
            Assert.IsTrue(directMenu.RestartRun());
            Assert.AreEqual(directMenu.gameObject.scene.buildIndex, directLoaded);
            Assert.IsNull(RunSession.TakeContinuationPayload(RunSession.SecondStagePath));
        }

        [Test]
        public void PauseMenu_NullHitStopAndConfigureReset_MaintainsMenuPauseState_AndBlocksDeadOrLockedResumeInput()
        {
            var player = CreateInitializedPlayerForRunSession(out var health, out var input);
            var runSession = Track(new GameObject("RunSession_Em03")).AddComponent<RunSession>();
            SetPrivateField(runSession, "_playerHealth", health);
            runSession.InitializeForScene(RunSession.ThirdStagePath);
            InvokeMethod(runSession, "Start");

            var menu = Track(new GameObject("PauseMenu_Em03")).AddComponent<PauseMenuController>();
            // Configure with hitStop == null to prove MenuPauseState is the authoritative lease counter
            menu.ConfigureForRunSession(runSession, player, input, hitStop: null);

            Assert.AreEqual(0, MenuPauseState.LeaseCount);
            Assert.IsFalse(MenuPauseState.IsPaused);
            Assert.IsTrue(menu.CanPause);

            // 1. OpenPause / Resume with null HitStop acquires & releases MenuPauseState cleanly
            Assert.IsTrue(menu.OpenPause());
            Assert.IsTrue(menu.IsPaused);
            Assert.IsTrue(MenuPauseState.IsPaused);
            Assert.AreEqual(1, MenuPauseState.LeaseCount);
            Assert.AreEqual(0f, Time.timeScale, 1e-4f);
            Assert.IsFalse(input.enabled);

            Assert.IsTrue(menu.Resume());
            Assert.IsFalse(menu.IsPaused);
            Assert.IsFalse(MenuPauseState.IsPaused);
            Assert.AreEqual(0, MenuPauseState.LeaseCount);
            Assert.AreEqual(1f, Time.timeScale, 1e-4f);
            Assert.IsTrue(input.enabled);

            // 2. Calling ConfigureForRunSession() while paused releases lease cleanly (LeaseCount == 0, Time.timeScale == 1f)
            Assert.IsTrue(menu.OpenPause());
            Assert.AreEqual(1, MenuPauseState.LeaseCount);
            Assert.AreEqual(0f, Time.timeScale, 1e-4f);
            menu.ConfigureForRunSession(runSession, player, input, hitStop: null);
            Assert.IsFalse(menu.IsPaused);
            Assert.IsFalse(MenuPauseState.IsPaused);
            Assert.AreEqual(0, MenuPauseState.LeaseCount, "ConfigureForRunSession() must release prior pause lease.");
            Assert.AreEqual(1f, Time.timeScale, 1e-4f);

            // 3. Resume() while player is in forced lock or scripted sequence keeps input disabled
            input.enabled = true;
            Assert.IsTrue(menu.OpenPause());
            Assert.IsFalse(input.enabled);
            player.EnterTransitionLock();
            Assert.IsTrue(player.IsInScriptedSequence);
            Assert.IsTrue(menu.Resume());
            Assert.AreEqual(0, MenuPauseState.LeaseCount);
            Assert.IsFalse(input.enabled, "Resume() while player is in scripted sequence must keep PlayerInputReader disabled.");

            player.RestorePlayerControlAndPhysics();
            Assert.IsFalse(player.IsInScriptedSequence);
            Assert.IsTrue(input.enabled);

            Assert.IsTrue(menu.OpenPause());
            player.BeginChokeLock(new Vector2(0f, 2f), 1);
            Assert.IsTrue(player.IsInForcedLock);
            Assert.IsTrue(menu.Resume());
            Assert.AreEqual(0, MenuPauseState.LeaseCount);
            Assert.IsFalse(input.enabled, "Resume() while player is in forced lock must keep PlayerInputReader disabled.");
            player.RestorePlayerControlAndPhysics();

            // 4. Dead player: CanPause == false AND Resume() while dead keeps PlayerInputReader disabled
            Assert.IsTrue(menu.OpenPause());
            Assert.IsFalse(input.enabled);
            Assert.IsTrue(health.TakeDamage(new DamageInfo(
                999, -1, 0f, 0f, false, null, bypassDamageFilter: true, bypassInvulnerability: true)));
            Assert.IsFalse(health.IsAlive);
            Assert.IsFalse(menu.CanPause, "CanPause must be false when Player is dead.");

            // If still paused at death, Resume() releases lease but must NOT re-enable input for a dead player
            if (menu.IsPaused)
            {
                Assert.IsTrue(menu.Resume());
            }
            Assert.AreEqual(0, MenuPauseState.LeaseCount);
            Assert.IsFalse(input.enabled, "Resume() while Player is dead must NEVER re-enable PlayerInputReader.");
            Assert.IsFalse(menu.OpenPause(), "OpenPause() must reject pausing when Player is dead.");
        }

        private PlayerController CreateInitializedPlayerForRunSession(out Health health, out PlayerInputReader input)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Features/Player/Prefabs/Player.prefab");
            Assert.IsNotNull(prefab, "Missing Player.prefab");
            var playerGo = Track((GameObject)PrefabUtility.InstantiatePrefab(prefab));
            var player = playerGo.GetComponent<PlayerController>();
            health = playerGo.GetComponent<Health>();
            input = playerGo.GetComponent<PlayerInputReader>();
            var animBridge = playerGo.GetComponentInChildren<PlayerAnimatorBridge>(true);

            InvokeMethod(health, "Awake");
            if (animBridge != null)
                InvokeMethod(animBridge, "Awake");
            InvokeMethod(input, "Awake");
            InvokeMethod(player, "Awake");
            InvokeMethod(player, "Start");
            return player;
        }

        private GameObject Track(GameObject go)
        {
            _created.Add(go);
            return go;
        }

        private static void InvokeMethod(object target, string methodName)
        {
            var method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(method, $"Missing method {target.GetType().Name}.{methodName}");
            method.Invoke(target, null);
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            var field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Missing field {target.GetType().Name}.{fieldName}");
            field.SetValue(target, value);
        }

        private static T GetPrivateField<T>(object target, string fieldName)
        {
            var field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Missing field {target.GetType().Name}.{fieldName}");
            return (T)field.GetValue(target);
        }

        private static void ResetMinimapStaticState()
        {
            typeof(MinimapHud)
                .GetMethod("ResetStaticState", BindingFlags.Static | BindingFlags.NonPublic)
                ?.Invoke(null, null);
        }
    }
}
