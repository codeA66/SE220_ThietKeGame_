using System;
using System.Collections.Generic;
using System.Threading;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.RunFlow;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace DeadCells.BossDeath.Tests
{
    public sealed class BossEncounterPhaseContractTests
    {
        private GameObject _root;
        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("__BossEncounterPhaseContractTests");
            RunSession.ClearContinuation();
            MinimapHud.SetSequenceBlocked(false);
            DarkFantasyHud.SetVisible(true);
            BossDamagePopup.ClearPoolForTests();
            Time.timeScale = 1f;
        }

        [TearDown]
        public void TearDown()
        {
            RunSession.ClearContinuation();
            MinimapHud.SetSequenceBlocked(false);
            DarkFantasyHud.SetVisible(true);
            BossDamagePopup.ClearPoolForTests();
            Time.timeScale = 1f;

            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_created[i]);
                }
            }

            _created.Clear();

            if (_root != null)
            {
                UnityEngine.Object.DestroyImmediate(_root);
                _root = null;
            }
        }

        [Test]
        public void Phase1LethalHit_FiresPhaseCompletedStrictlyOnce_NeverCallsRunSessionCompleteRun_AndCleansUpActiveState()
        {
            EncounterRig rig = CreateEncounterRig(includeDeathBoss: true, maxBossHealth: 1000);
            int phaseCompletedCount = 0;
            int runCompletedCount = 0;
            int defeatSequenceInvoked = 0;

            rig.RunSession.Completed += () => runCompletedCount++;
            rig.DeathBoss.PhaseCompleted += _ => phaseCompletedCount++;

            var pendingDefeat = new AwaitableCompletionSource();
            rig.DeathBoss.DefeatSequenceRunner = ct =>
            {
                defeatSequenceInvoked++;
                ct.Register(() => pendingDefeat.TrySetCanceled());
                return pendingDefeat.Awaitable;
            };

            rig.Encounter.StartEncounter();

            // Seed active orbs, sickles, scythe, Choke lock, ultiDarkness, camera focus override, and hidden HUD.
            rig.DeathBoss.Context.Souls.OrbSpawner = (slot, pos) =>
            {
                var orbGo = CreateObject($"FakeOrb_{slot}");
                return new FakeSoulOrbVisual(orbGo);
            };
            rig.DeathBoss.Context.Souls.StealSoul(3, rig.Player.Body.position + Vector2.up * 1.5f, rig.DeathBoss.transform.position);
            rig.DeathBoss.Context.RegisterActiveScythe(CreateObject("ActiveScythe"));
            rig.DeathBoss.Context.RegisterActiveSickle(CreateObject("ActiveSickle_0"));
            rig.DeathBoss.Context.RegisterActiveSickle(CreateObject("ActiveSickle_1"));

            rig.Player.Controller.BeginChokeLock(new Vector2(2f, 3f), -1);
            rig.UltiDarknessOverlay.alpha = 0.85f;
            rig.UltiDarknessObject.SetActive(true);
            rig.CameraFollow.BeginFocusOverride(new Vector2(4f, 4f), 0.3f, 5.5f);
            DarkFantasyHud.SetVisible(false);

            Assert.AreEqual(3, rig.DeathBoss.Context.Souls.SoulLevel);
            Assert.AreEqual(2, rig.DeathBoss.Context.ActiveSickleCount);
            Assert.IsTrue(rig.Player.Controller.IsInForcedLock);
            Assert.IsTrue(rig.CameraFollow.IsFocusOverrideActive);
            Assert.IsFalse(DarkFantasyHud.IsVisible);

            // Two same-frame lethal hits (normal + bypass)
            Assert.IsTrue(rig.DeathBoss.Health.TakeDamage(new DamageInfo(9999, 1, 0f, 0f, true, rig.Player.PlayerGo)));
            Assert.IsTrue(rig.DeathBoss.Health.TakeDamage(new DamageInfo(
                amount: 9999,
                direction: 1,
                knockback: 0f,
                stun: 0f,
                isCritical: true,
                source: rig.Player.PlayerGo,
                bypassDamageFilter: true,
                bypassInvulnerability: true)));

            Assert.AreEqual(1, phaseCompletedCount, "PhaseCompleted must fire strictly once even on duplicate lethal hits.");
            Assert.AreEqual(1, rig.DeathBoss.Health.Current, "Lethal interception must clamp HP to 1 and suppress Health.Died.");
            Assert.AreEqual(1, defeatSequenceInvoked, "Last phase lethal hit must launch defeat sequence.");
            Assert.IsFalse(rig.RunSession.IsCompleted, "Phase 1 lethal hit must NEVER call RunSession.CompleteRun().");
            Assert.AreEqual(0, runCompletedCount);

            // Verify 100% active state cleanup
            Assert.AreEqual(0, rig.DeathBoss.Context.Souls.SoulLevel);
            Assert.AreEqual(0, rig.DeathBoss.Context.Souls.ActiveOrbs.Count);
            Assert.IsNull(rig.DeathBoss.Context.ActiveScythe);
            Assert.AreEqual(0, rig.DeathBoss.Context.ActiveSickleCount);
            Assert.AreEqual(0, rig.DeathBoss.Context.ActiveSubEntities.Count);
            Assert.IsFalse(rig.Player.Controller.IsInForcedLock, "Choke lock must be released on phase completion.");
            Assert.AreEqual(RigidbodyType2D.Dynamic, rig.Player.Body.bodyType);
            Assert.AreEqual(0f, rig.UltiDarknessOverlay.alpha, 1e-5f);
            Assert.IsFalse(rig.UltiDarknessObject.activeSelf);
            Assert.IsFalse(rig.CameraFollow.IsFocusOverrideActive);
            Assert.IsTrue(DarkFantasyHud.IsVisible);
            Assert.IsFalse(rig.ExitCollider.enabled, "DAExit must stay locked until defeat sequence finishes.");

            pendingDefeat.TrySetResult();
        }

        [Test]
        public void BossEncounterController_LastPhaseCompleted_RunsDefeatSequenceAndUnlocksExit_NeverCompletesRunDirectly()
        {
            EncounterRig rig = CreateEncounterRig(includeDeathBoss: true, maxBossHealth: 1000);
            int defeatCalls = 0;
            bool minimapBlockedDuringDefeat = false;

            rig.DeathBoss.DefeatSequenceRunner = ct =>
            {
                defeatCalls++;
                minimapBlockedDuringDefeat = MinimapHud.IsSequenceBlocked;
                return BossUnscaledWait.Completed();
            };

            // Before fight/defeat, BossDoor is closed on layer Ground (6) and DAExit collider is disabled.
            Assert.IsTrue(rig.BossDoorWall.IsClosed);
            Assert.AreEqual(DeathArenaWall.GroundLayer, rig.BossDoorWall.gameObject.layer);
            Assert.IsFalse(rig.ExitCollider.enabled);
            Assert.IsFalse(rig.Encounter.IsExitUnlocked);

            rig.Encounter.StartEncounter();
            rig.LeftWall.Close(animate: false);
            rig.RightWall.Close(animate: false);
            Assert.IsTrue(rig.BossHud.IsVisible);
            Assert.AreSame(rig.DeathBoss.Health, rig.BossHud.BoundHealth);

            // Lethal hit completes the final phase
            Assert.IsTrue(rig.DeathBoss.Health.TakeDamage(new DamageInfo(5000, 1, 0f, 0f, true, rig.Player.PlayerGo)));

            Assert.AreEqual(1, defeatCalls);
            Assert.IsTrue(minimapBlockedDuringDefeat, "MinimapHud must be sequence-blocked during defeat sequence.");
            Assert.IsFalse(MinimapHud.IsSequenceBlocked, "MinimapHud must be unblocked after defeat sequence finishes.");
            Assert.IsTrue(rig.Encounter.DefeatStarted);
            Assert.IsTrue(rig.Encounter.IsEncounterCompleted);
            Assert.IsTrue(rig.Encounter.IsExitUnlocked);
            Assert.IsFalse(rig.LeftWall.IsClosed);
            Assert.IsFalse(rig.RightWall.IsClosed);
            Assert.IsFalse(rig.BossDoorWall.IsClosed);
            Assert.IsTrue(rig.ExitCollider.enabled, "UnlockExit must enable DAExit LevelExitTrigger collider.");
            Assert.IsFalse(rig.BossHud.IsVisible);
            Assert.IsNull(rig.BossHud.BoundHealth);
            Assert.IsFalse(rig.RunSession.IsCompleted, "BossEncounterController must NEVER call RunSession.CompleteRun() directly.");

            // Walking into the unlocked DAExit LevelExitTrigger completes the run.
            BossDeathPlayerTestHarness.InvokePrivateMethod(rig.ExitTrigger, "OnTriggerEnter2D", rig.Player.Collider);
            Assert.IsTrue(rig.RunSession.IsCompleted, "Entering unlocked DAExit must complete the run.");
        }

        [Test]
        public void BossEncounterController_TwoPhasesConfigured_HandsOffToPhase2AndRebindsHealthHud()
        {
            EncounterRig rig = CreateEncounterRig(includeDeathBoss: false, maxBossHealth: 1000);
            FakeBossPhase phase1 = CreateFakePhase("death-phase-1", "Death", 1000);
            FakeBossPhase phase2 = CreateFakePhase("death-phase-2", "Death Awakened", 1600);

            int transitionCalls = 0;
            IBossPhase handedFrom = null;
            IBossPhase handedTo = null;
            rig.Encounter.PhaseTransitionSequence = (from, to, ct) =>
            {
                transitionCalls++;
                handedFrom = from;
                handedTo = to;
                return BossUnscaledWait.Completed();
            };

            rig.Encounter.SetPhases(new IBossPhase[] { phase1, phase2 });
            rig.Encounter.StartEncounter();

            Assert.AreEqual(0, rig.Encounter.CurrentPhaseIndex);
            Assert.AreSame(phase1, rig.Encounter.ActivePhase);
            Assert.AreSame(phase1.Health, rig.BossHud.BoundHealth);
            Assert.AreEqual("Death", rig.BossHud.DisplayName);
            Assert.AreEqual(1, phase1.BeginCombatCount);
            Assert.AreEqual(0, phase2.BeginCombatCount);

            // Complete Phase 1 -> must hand off to Phase 2 and rebind BossHealthBarHud without unlocking exit.
            phase1.RaisePhaseCompleted();

            Assert.AreEqual(1, transitionCalls);
            Assert.AreSame(phase1, handedFrom);
            Assert.AreSame(phase2, handedTo);
            Assert.AreEqual(0, phase1.DefeatSequenceCount);
            Assert.AreEqual(1, rig.Encounter.CurrentPhaseIndex);
            Assert.AreSame(phase2, rig.Encounter.ActivePhase);
            Assert.AreEqual(1, phase2.PrepareForIntroCount);
            Assert.AreEqual(1, phase2.BeginCombatCount);
            Assert.AreSame(phase2.Health, rig.BossHud.BoundHealth);
            Assert.AreEqual("Death Awakened", rig.BossHud.DisplayName);
            Assert.IsTrue(rig.BossHud.IsVisible);
            Assert.IsFalse(rig.Encounter.IsExitUnlocked);
            Assert.IsFalse(rig.ExitCollider.enabled);
            Assert.IsFalse(rig.RunSession.IsCompleted);

            // Complete Phase 2 (last phase) -> runs defeat sequence & unlocks exit without calling CompleteRun directly.
            phase2.RaisePhaseCompleted();

            Assert.AreEqual(1, phase2.DefeatSequenceCount);
            Assert.IsTrue(rig.Encounter.IsExitUnlocked);
            Assert.IsTrue(rig.ExitCollider.enabled);
            Assert.IsFalse(rig.BossHud.IsVisible);
            Assert.IsNull(rig.BossHud.BoundHealth);
            Assert.IsFalse(rig.RunSession.IsCompleted);
        }

        [Test]
        public void BossEncounterController_OnPlayerDefeatedOrAbort_CancelsTokenRestoresPlayerCameraHudTimeScaleAndClearsEntities()
        {
            // Part A: Player defeat cancels in-flight sequence token and restores all systems.
            EncounterRig rig = CreateEncounterRig(includeDeathBoss: true, maxBossHealth: 1000);
            CancellationToken capturedToken = default;
            var pendingWait = new AwaitableCompletionSource();
            rig.Encounter.WaitUnscaled = (_, ct) =>
            {
                capturedToken = ct;
                ct.Register(() => pendingWait.TrySetCanceled());
                return pendingWait.Awaitable;
            };

            rig.Encounter.TriggerRoomIntro();
            Assert.IsTrue(capturedToken.CanBeCanceled);
            Assert.IsFalse(capturedToken.IsCancellationRequested);

            // Seed dirty mid-encounter state
            rig.DeathBoss.Context.Souls.OrbSpawner = (slot, _) => new FakeSoulOrbVisual(CreateObject($"AbortOrb_{slot}"));
            rig.DeathBoss.Context.Souls.StealSoul(2, rig.Player.Body.position, rig.DeathBoss.transform.position);
            rig.DeathBoss.Context.RegisterActiveScythe(CreateObject("AbortScythe"));
            rig.DeathBoss.Context.RegisterActiveSickle(CreateObject("AbortSickle"));

            rig.Player.Controller.BeginChokeLock(new Vector2(1f, 2f), 1);
            rig.CameraFollow.BeginFocusOverride(new Vector2(6f, 4f), 0.3f, 5.2f);
            rig.UltiDarknessOverlay.alpha = 0.9f;
            rig.UltiDarknessObject.SetActive(true);
            rig.FadeOverlay.SetAlphaImmediate(0.7f);
            DarkFantasyHud.SetVisible(false);
            MinimapHud.SetSequenceBlocked(true);
            rig.HitStop.Trigger(1.0f);
            Assert.AreEqual(0f, Time.timeScale, 1e-5f);

            // Kill Player -> triggers Player.Health.Died & RunSession.Defeated -> AbortAndCleanup()
            Assert.IsTrue(rig.Player.Health.TakeDamage(new DamageInfo(
                amount: 999,
                direction: -1,
                knockback: 0f,
                stun: 0f,
                isCritical: false,
                source: _root,
                bypassDamageFilter: true,
                bypassInvulnerability: true)));

            Assert.IsTrue(capturedToken.IsCancellationRequested, "Player defeat must immediately cancel sequence token.");
            Assert.AreEqual(0, rig.DeathBoss.Context.Souls.SoulLevel);
            Assert.AreEqual(0, rig.DeathBoss.Context.ActiveSubEntities.Count);
            Assert.IsFalse(rig.Player.Controller.IsInForcedLock);
            Assert.IsFalse(rig.Player.Controller.IsInScriptedSequence);
            Assert.AreEqual(RigidbodyType2D.Dynamic, rig.Player.Body.bodyType);
            Assert.IsTrue(rig.Player.Input.enabled);
            Assert.IsFalse(rig.CameraFollow.IsFocusOverrideActive);
            Assert.IsTrue(DarkFantasyHud.IsVisible);
            Assert.IsFalse(MinimapHud.IsSequenceBlocked);
            Assert.IsFalse(rig.BossHud.IsVisible);
            Assert.IsNull(rig.BossHud.BoundHealth);
            Assert.AreEqual(0f, rig.UltiDarknessOverlay.alpha, 1e-5f);
            Assert.IsFalse(rig.UltiDarknessObject.activeSelf);
            Assert.AreEqual(0f, rig.FadeOverlay.CurrentAlpha, 1e-5f);
            Assert.AreEqual(1f, Time.timeScale, 1e-5f, "Non-menu HitStop must be canceled back to Time.timeScale == 1f.");

            // Part B: Explicit AbortAndCleanup() also clears HitStop slow-mo and preserves menu-paused HitStop cleanly.
            EncounterRig abortRig = CreateEncounterRig(includeDeathBoss: true, maxBossHealth: 1000);
            CancellationToken abortToken = default;
            var abortWait = new AwaitableCompletionSource();
            abortRig.Encounter.WaitUnscaled = (_, ct) =>
            {
                abortToken = ct;
                ct.Register(() => abortWait.TrySetCanceled());
                return abortWait.Awaitable;
            };

            abortRig.Encounter.TriggerRoomIntro();
            abortRig.HitStop.Slow(1.0f, 0.25f);
            Assert.AreEqual(0.25f, Time.timeScale, 1e-4f);

            abortRig.Encounter.AbortAndCleanup();

            Assert.IsTrue(abortToken.IsCancellationRequested);
            Assert.AreEqual(1f, Time.timeScale, 1e-5f);
            Assert.IsFalse(abortRig.Player.Controller.IsInScriptedSequence);
            Assert.IsTrue(DarkFantasyHud.IsVisible);
            Assert.IsFalse(MinimapHud.IsSequenceBlocked);

            // Verify menu pause guard: ResetNonMenuHitStop must NOT override an active menu pause.
            // Use a clean HitStop instance because EditMode suppresses MonoBehaviour.OnDisable on enabled=false.
            HitStop menuPauseHitStop = CreateObject("MenuPauseHitStop").AddComponent<HitStop>();
            menuPauseHitStop.SetMenuPaused(true);
            Assert.IsTrue(menuPauseHitStop.IsMenuPaused);
            Assert.AreEqual(0f, Time.timeScale, 1e-5f);
            BossEncounterController.ResetNonMenuHitStop(menuPauseHitStop);
            Assert.AreEqual(0f, Time.timeScale, 1e-5f, "Active menu pause must never be clobbered by non-menu HitStop reset.");
            menuPauseHitStop.SetMenuPaused(false);
            Assert.AreEqual(1f, Time.timeScale, 1e-5f);
        }

        [Test]
        public void ExitToDeathTrigger_OneShotGuard_CleanUnregisterOnDisable_AndKeepsPlayerLockedDuringSuccessfulLoadSceneAsync()
        {
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(10f, 1f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");

            GameObject runGo = CreateObject("RunSession");
            RunSession runSession = runGo.AddComponent<RunSession>();
            BossDeathPlayerTestHarness.SetPrivateField(runSession, "_playerHealth", player.Health);
            runSession.InitializeForScene(RunSession.SecondStagePath);

            GameObject camGo = CreateObject("MainCamera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            CameraFollow2D cameraFollow = camGo.AddComponent<CameraFollow2D>();
            BossDeathPlayerTestHarness.SetPrivateField(cameraFollow, "_target", player.PlayerGo.transform);

            GameObject fadeGo = CreateObject("FadeOverlay");
            CanvasGroup fadeGroup = fadeGo.AddComponent<CanvasGroup>();
            BossScreenFadeOverlay fadeOverlay = fadeGo.AddComponent<BossScreenFadeOverlay>();
            fadeOverlay.Configure(fadeGroup);

            HitStop hitStop = CreateObject("HitStop").AddComponent<HitStop>();
            SpriteRenderer whiteGradient = CreateObject("WhiteGradient").AddComponent<SpriteRenderer>();
            whiteGradient.gameObject.SetActive(false);

            GameObject exitDoorGo = CreateObject("ExitDoor");
            LevelExitTrigger exitTrigger = exitDoorGo.AddComponent<LevelExitTrigger>();
            exitTrigger.Configure(runSession);

            ExitToDeathTrigger deathTrigger = exitDoorGo.AddComponent<ExitToDeathTrigger>();
            deathTrigger.Configure(
                exitTrigger,
                runSession,
                player.Controller,
                cameraFollow,
                fadeOverlay,
                hitStop,
                whiteGradientOverlay: whiteGradient,
                deathArenaBuildIndex: 2);

            Assert.IsNotNull(exitTrigger.CustomTransitionHandler, "OnEnable/Configure must register custom transition handler.");

            // Case 1: Successful LoadSceneAsync -> one-shot guard + Player remains locked/kinematic underground.
            int loadCalls = 0;
            int loadedIndex = -1;
            deathTrigger.WaitUnscaled = (_, ct) =>
            {
                ct.ThrowIfCancellationRequested();
                return BossUnscaledWait.Completed();
            };
            deathTrigger.UnscaledDeltaTimeProvider = () => 0.1f;
            deathTrigger.SceneLoader = idx =>
            {
                loadCalls++;
                loadedIndex = idx;
                return true;
            };

            BossDeathPlayerTestHarness.InvokePrivateMethod(exitTrigger, "OnTriggerEnter2D", player.Collider);
            BossDeathPlayerTestHarness.InvokePrivateMethod(exitTrigger, "OnTriggerEnter2D", player.Collider);

            Assert.IsTrue(deathTrigger.HasTriggered);
            Assert.AreEqual(1, deathTrigger.TriggerInvocationCount, "One-shot guard must reject duplicate triggers.");
            Assert.AreEqual(1, loadCalls);
            Assert.AreEqual(2, loadedIndex);
            Assert.IsTrue(deathTrigger.LastSceneLoadStarted);
            Assert.IsFalse(runSession.IsCompleted, "ExitToDeathTrigger must intercept transition and never call CompleteRun.");
            Assert.IsTrue(player.Controller.IsInForcedLock,
                "Player MUST stay in ForcedDive kinematic lock while LoadSceneAsync succeeds.");
            Assert.AreEqual(RigidbodyType2D.Kinematic, player.Body.bodyType);

            RunSession.StageContinuationPayload? payload = RunSession.TakeContinuationPayload(RunSession.ThirdStagePath);
            Assert.IsTrue(payload.HasValue, "ExitToAdeleSequence must stage continuation payload for DeathArena.");
            Assert.AreEqual(EnterDeathArenaSequence.ArrivalCinematicId, payload.Value.ArrivalCinematicId);
            Assert.AreEqual(RunSession.SecondStagePath, payload.Value.OriginScenePath);

            // Case 2: LoadSceneAsync fails (returns false/null) -> restores Player control/physics & unblocks minimap.
            player.Controller.RestorePlayerControlAndPhysics();
            deathTrigger.ResetForTests();
            deathTrigger.SceneLoader = _ => false;

            BossDeathPlayerTestHarness.InvokePrivateMethod(exitTrigger, "OnTriggerEnter2D", player.Collider);

            Assert.IsFalse(deathTrigger.LastSceneLoadStarted);
            Assert.IsFalse(player.Controller.IsInForcedLock, "Failed LoadSceneAsync must restore Player control/physics.");
            Assert.AreEqual(RigidbodyType2D.Dynamic, player.Body.bodyType);
            Assert.IsFalse(MinimapHud.IsSequenceBlocked);
            Assert.AreEqual(0f, fadeOverlay.CurrentAlpha, 1e-5f);
            Assert.IsFalse(RunSession.TakeContinuationPayload(RunSession.ThirdStagePath).HasValue,
                "Failed scene load must clear staged continuation payload.");

            // Case 3: Canceled mid-sequence -> restores Player control/physics & unblocks minimap.
            deathTrigger.ResetForTests();
            var pendingExitWait = new AwaitableCompletionSource();
            deathTrigger.WaitUnscaled = (_, ct) =>
            {
                ct.Register(() => pendingExitWait.TrySetCanceled());
                return pendingExitWait.Awaitable;
            };
            deathTrigger.SceneLoader = _ => true;

            BossDeathPlayerTestHarness.InvokePrivateMethod(exitTrigger, "OnTriggerEnter2D", player.Collider);
            Assert.IsTrue(player.Controller.IsInScriptedSequence);
            Assert.IsTrue(MinimapHud.IsSequenceBlocked);

            deathTrigger.AbortSequence();

            Assert.IsFalse(deathTrigger.LastSceneLoadStarted);
            Assert.IsFalse(player.Controller.IsInScriptedSequence);
            Assert.IsFalse(player.Controller.IsInForcedLock);
            Assert.AreEqual(RigidbodyType2D.Dynamic, player.Body.bodyType);
            Assert.IsFalse(MinimapHud.IsSequenceBlocked);

            // Case 4: OnDisable unregisters ONLY when LevelExitTrigger still holds ExitToDeathTrigger's bound handler.
            // EditMode does not auto-invoke OnEnable/OnDisable on non-[ExecuteAlways] components, so invoke them explicitly.
            deathTrigger.enabled = false;
            BossDeathPlayerTestHarness.InvokePrivateMethod(deathTrigger, "OnDisable");
            Assert.IsNull(exitTrigger.CustomTransitionHandler, "OnDisable must clear owned custom transition handler.");

            deathTrigger.enabled = true;
            BossDeathPlayerTestHarness.InvokePrivateMethod(deathTrigger, "OnEnable");
            Assert.IsNotNull(exitTrigger.CustomTransitionHandler);

            Func<RunSession, bool> foreignHandler = _ => false;
            exitTrigger.SetCustomTransitionHandler(foreignHandler);
            deathTrigger.enabled = false;
            BossDeathPlayerTestHarness.InvokePrivateMethod(deathTrigger, "OnDisable");
            Assert.AreSame(foreignHandler, exitTrigger.CustomTransitionHandler,
                "OnDisable must NOT clobber a different custom transition handler.");
        }

        [Test]
        public void EnterRoomDeathBossSequence_HoldToSkip0Point6s_SnapsFinalStateAndGrants0Point5sGrace()
        {
            EncounterRig rig = CreateEncounterRig(includeDeathBoss: true, maxBossHealth: 1000);
            rig.Encounter.WaitUnscaled = (_, ct) =>
            {
                ct.ThrowIfCancellationRequested();
                return BossUnscaledWait.Completed();
            };
            rig.Encounter.UnscaledDeltaTimeProvider = () => 0.1f;

            // Place Death off-spot initially to prove atomic snap on skip
            rig.DeathBoss.transform.position = new Vector3(-20f, 18f, 0f);
            rig.ShadowBackground.gameObject.SetActive(false);
            rig.ShadowForeground.gameObject.SetActive(false);
            rig.HitStop.Trigger(0.5f);

            // Hold skip input for 0.6s unscaled
            rig.Player.Input.SetSkipHeldForTests(true);
            rig.Encounter.TriggerRoomIntro();

            Assert.IsTrue(rig.Encounter.LastIntroWasSkipped, "Holding skip for 0.6s unscaled must trigger atomic skip.");
            Assert.Less(
                Vector2.Distance((Vector2)rig.DeathBoss.transform.position, rig.Bounds.BossSpotPosition),
                0.01f,
                "Hold-to-Skip must snap Death atomically to BossSpotPosition.");
            Assert.IsTrue(rig.LeftWall.IsClosed);
            Assert.AreEqual(1f, rig.LeftWall.SlideProgress, 1e-4f);
            Assert.IsTrue(rig.LeftWall.WallCollider.enabled);
            Assert.IsTrue(rig.RightWall.IsClosed);
            Assert.AreEqual(1f, rig.RightWall.SlideProgress, 1e-4f);
            Assert.IsTrue(rig.RightWall.WallCollider.enabled);
            Assert.IsTrue(rig.BossDoorWall.IsClosed);
            Assert.IsFalse(rig.ExitCollider.enabled);
            Assert.AreSame(rig.DeathBoss.Health, rig.BossHud.BoundHealth);
            Assert.IsTrue(rig.BossHud.IsVisible);
            Assert.AreEqual(1f, rig.BossHud.CurrentAlpha, 1e-4f);
            Assert.IsTrue(rig.Encounter.IsBossMusicPlaying);
            Assert.IsFalse(rig.ShadowBackground.gameObject.activeSelf);
            Assert.IsFalse(rig.ShadowForeground.gameObject.activeSelf);
            Assert.IsFalse(rig.CameraFollow.IsFocusOverrideActive);
            Assert.IsTrue(DarkFantasyHud.IsVisible);
            Assert.IsFalse(MinimapHud.IsSequenceBlocked);
            Assert.AreEqual(1f, Time.timeScale, 1e-5f);
            Assert.IsFalse(rig.Player.Controller.IsInScriptedSequence);
            Assert.IsFalse(rig.Player.Controller.IsInForcedLock);
            Assert.AreEqual(RigidbodyType2D.Dynamic, rig.Player.Body.bodyType);
            Assert.AreNotSame(rig.DeathBoss.DormantState, rig.DeathBoss.ActiveState,
                "Intro completion/skip must begin boss combat.");

            // Verify 0.5s unscaled post-cutscene grace is granted and blocks hits during window
            Assert.IsTrue(rig.Player.Controller.IsPostCutsceneGraceActive);
            Assert.IsFalse(rig.Player.Health.TakeDamage(new DamageInfo(20, -1, 2f, 0.2f, false, rig.DeathBoss.gameObject)));
            Assert.AreEqual(100, rig.Player.Health.Current);

            rig.Player.Controller.AdvancePostCutsceneGrace(0.45f);
            Assert.IsTrue(rig.Player.Controller.IsPostCutsceneGraceActive, "Grace must still be active at 0.45s.");

            rig.Player.Controller.AdvancePostCutsceneGrace(0.10f);
            Assert.IsFalse(rig.Player.Controller.IsPostCutsceneGraceActive, "Grace must expire after 0.5s.");

            rig.Player.Input.SetSkipHeldForTests(false);
        }

        [Test]
        public void EnterDeathArenaSequence_DirectPlaySkipsDropIn_AndArrivalCinematicIdRunsDropInWithGrace()
        {
            // Direct Play (IncomingArrivalCinematicId == null): places Player at EntranceSpawnPosition without drop-in.
            EncounterRig directRig = CreateEncounterRig(includeDeathBoss: true, maxBossHealth: 1000);
            directRig.RunSession.InitializeForScene(RunSession.ThirdStagePath);
            directRig.Encounter.BeginArrivalIfNeeded();

            Assert.IsFalse(directRig.Encounter.ArrivalPlayed);
            Assert.Less(
                Vector2.Distance((Vector2)directRig.Player.PlayerGo.transform.position, directRig.Bounds.EntranceSpawnPosition),
                0.01f);
            Assert.AreEqual(0f, directRig.FadeOverlay.CurrentAlpha, 1e-5f);

            // Arrival from Main_Level (IncomingArrivalCinematicId == "EnterDeathArena"): runs fade 1->0, drop-in, restores & grants 0.5s grace.
            EncounterRig arrivalRig = CreateEncounterRig(includeDeathBoss: true, maxBossHealth: 1000);
            Assert.IsTrue(RunSession.TryAdvanceStage(
                RunSession.SecondStagePath,
                RunSession.FirstStagePath,
                arrivalRig.Player.Controller.CaptureRunProgress(),
                EnterDeathArenaSequence.ArrivalCinematicId));
            arrivalRig.RunSession.InitializeForScene(RunSession.ThirdStagePath);

            bool sawFullBlackBeforeFade = false;
            arrivalRig.Encounter.WaitUnscaled = (seconds, ct) =>
            {
                ct.ThrowIfCancellationRequested();
                if (Mathf.Approximately(seconds, EnterDeathArenaSequence.FadeInDurationSeconds))
                {
                    sawFullBlackBeforeFade = Mathf.Approximately(arrivalRig.FadeOverlay.CurrentAlpha, 1f);
                }

                return BossUnscaledWait.Completed();
            };
            arrivalRig.Encounter.UnscaledDeltaTimeProvider = () => 0.5f;

            arrivalRig.Encounter.BeginArrivalIfNeeded();

            Assert.IsTrue(arrivalRig.Encounter.ArrivalPlayed);
            Assert.IsTrue(sawFullBlackBeforeFade, "EnterDeathArenaSequence must set FadeOverlay alpha to 1f immediately before fading out.");
            Assert.AreEqual(0f, arrivalRig.FadeOverlay.CurrentAlpha, 1e-5f);
            Assert.IsFalse(MinimapHud.IsSequenceBlocked);
            Assert.IsFalse(arrivalRig.Player.Controller.IsInForcedLock);
            Assert.AreEqual(RigidbodyType2D.Dynamic, arrivalRig.Player.Body.bodyType);
            Assert.IsTrue(arrivalRig.Player.Controller.IsPostCutsceneGraceActive, "Arrival must grant 0.5s post-cutscene grace.");
        }

        [Test]
        public void EnterRoomDeathBossSequence_UnskippedFullPass_RunsSequentialShadowsHorizontalEmergenceLetterboxAndScream()
        {
            EncounterRig rig = CreateEncounterRig(includeDeathBoss: true, maxBossHealth: 1000);

            GameObject lbGo = CreateUiObject("CinematicLetterbox");
            CanvasGroup barsCg = CreateUiObject("Bars").AddComponent<CanvasGroup>();
            RectTransform topBar = CreateUiObject("TopBar").GetComponent<RectTransform>();
            RectTransform bottomBar = CreateUiObject("BottomBar").GetComponent<RectTransform>();
            CanvasGroup skipCg = CreateUiObject("SkipPrompt").AddComponent<CanvasGroup>();
            RectTransform skipFill = CreateUiObject("SkipFill").GetComponent<RectTransform>();
            BossCinematicLetterboxOverlay letterbox = lbGo.AddComponent<BossCinematicLetterboxOverlay>();
            letterbox.Configure(barsCg, topBar, bottomBar, skipCg, skipFill, hitStop: rig.HitStop);

            bool sawLetterboxDuringIntro = false;
            bool sawBossHiddenInitially = false;
            bool sawBgWithoutFg = false;
            bool sawFgWithoutBg = false;

            var seq = new EnterRoomDeathBossSequence();
            var settings = new EnterRoomDeathBossSequence.Settings
            {
                ActivePhase = rig.DeathBoss,
                BossTransform = rig.DeathBoss.transform,
                DeathBossController = rig.DeathBoss,
                Player = rig.Player.Controller,
                PlayerInput = rig.Player.Input,
                Bounds = rig.Bounds,
                LeftArenaWall = rig.LeftWall,
                RightArenaWall = rig.RightWall,
                LockBossDoor = rig.Encounter.LockBossDoor,
                BossHealthBarHud = rig.BossHud,
                BossTitleCanvasGroup = rig.TitleCanvasGroup,
                Letterbox = letterbox,
                ScreenFlashOverlay = rig.FlashOverlay,
                CameraFollow = rig.CameraFollow,
                HitStop = rig.HitStop,
                ShadowBackground = rig.ShadowBackground,
                ShadowForeground = rig.ShadowForeground,
                StartBossMusic = _ => { },
                UnscaledDeltaTimeProvider = () => 0.1f,
                WaitUnscaled = (_, ct) =>
                {
                    ct.ThrowIfCancellationRequested();
                    if (letterbox.TargetBarAmount >= 0.99f)
                    {
                        sawLetterboxDuringIntro = true;
                    }

                    if (rig.DeathBoss.Context.IsBossVisualHidden)
                    {
                        sawBossHiddenInitially = true;
                    }

                    bool bgActive = rig.ShadowBackground.gameObject.activeSelf;
                    bool fgActive = rig.ShadowForeground.gameObject.activeSelf;
                    Assert.IsFalse(bgActive && fgActive, "Background and foreground phantom shadows must fly sequentially, never simultaneously.");
                    if (bgActive)
                    {
                        sawBgWithoutFg = true;
                    }

                    if (fgActive)
                    {
                        sawFgWithoutBg = true;
                    }

                    return BossUnscaledWait.Completed();
                }
            };

            bool ok = seq.RunAsync(settings, CancellationToken.None).GetAwaiter().GetResult();

            Assert.IsTrue(ok);
            Assert.IsFalse(seq.WasSkipped);
            Assert.IsTrue(seq.PlayedSequentialShadows, "Intro must complete sequential background -> foreground shadow passes.");
            Assert.IsTrue(seq.PlayedArrivalScream, "Intro must play Boss arrival scream stinger.");
            Assert.IsTrue(sawLetterboxDuringIntro, "Widescreen letterbox must engage during Boss intro.");
            Assert.IsTrue(sawBossHiddenInitially, "Boss Death must start hidden off-screen right before emergence.");
            Assert.IsTrue(sawBgWithoutFg, "AdeleShadow_background must sweep solo before foreground pass.");
            Assert.IsTrue(sawFgWithoutBg, "AdeleShadow_foreground must sweep solo after background pass.");
            Assert.IsFalse(rig.DeathBoss.Context.IsBossVisualHidden, "Boss Death must be visible after intro finishes.");
            Assert.AreEqual(0f, letterbox.CurrentBarAmount, 1e-4f, "Letterbox must reset cleanly on synchronous finish.");
            Assert.IsFalse(letterbox.IsSkipPromptVisible, "Skip prompt must hide cleanly after intro.");
            Assert.Less(Vector2.Distance((Vector2)rig.DeathBoss.transform.position, rig.Bounds.BossSpotPosition), 0.01f);
            Assert.IsTrue(rig.LeftWall.IsClosed);
            Assert.IsTrue(rig.RightWall.IsClosed);
            Assert.IsTrue(rig.Player.Controller.IsPostCutsceneGraceActive);
        }

        [Test]
        public void BossCinematicLetterboxOverlay_TicksSmoothlyRespectsMenuPauseAndTracksSkipProgress()
        {
            HitStop hitStop = CreateObject("LetterboxHitStop").AddComponent<HitStop>();
            GameObject lbGo = CreateUiObject("LetterboxTest");
            CanvasGroup barsCg = CreateUiObject("Bars").AddComponent<CanvasGroup>();
            RectTransform topBar = CreateUiObject("TopBar").GetComponent<RectTransform>();
            RectTransform bottomBar = CreateUiObject("BottomBar").GetComponent<RectTransform>();
            CanvasGroup skipCg = CreateUiObject("SkipPrompt").AddComponent<CanvasGroup>();
            RectTransform skipFill = CreateUiObject("SkipFill").GetComponent<RectTransform>();
            BossCinematicLetterboxOverlay letterbox = lbGo.AddComponent<BossCinematicLetterboxOverlay>();
            letterbox.Configure(barsCg, topBar, bottomBar, skipCg, skipFill, hitStop: hitStop);

            letterbox.Show(0.4f, showSkipPrompt: true);
            letterbox.Tick(0.2f);
            Assert.Greater(letterbox.CurrentBarAmount, 0.5f, "Cubic ease-out should pass midpoint at t=0.5.");
            Assert.Less(letterbox.CurrentBarAmount, 1.0f);

            // Menu pause must freeze bar progression cleanly
            float pausedAmount = letterbox.CurrentBarAmount;
            hitStop.SetMenuPaused(true);
            letterbox.Tick(0.5f);
            Assert.AreEqual(pausedAmount, letterbox.CurrentBarAmount, 1e-5f, "Menu pause must halt letterbox animation.");
            hitStop.SetMenuPaused(false);

            letterbox.Tick(0.3f);
            Assert.AreEqual(1f, letterbox.CurrentBarAmount, 1e-4f);
            Assert.AreEqual(1f - letterbox.BarHeightFraction, topBar.anchorMin.y, 1e-4f);
            Assert.AreEqual(letterbox.BarHeightFraction, bottomBar.anchorMax.y, 1e-4f);

            letterbox.SetSkipProgress(0.5f, visible: true);
            Assert.AreEqual(0.5f, skipFill.anchorMax.x, 1e-4f);
            Assert.Greater(skipCg.alpha, 0.9f);

            letterbox.ResetImmediate();
            Assert.AreEqual(0f, letterbox.CurrentBarAmount, 1e-5f);
            Assert.AreEqual(0f, skipCg.alpha, 1e-5f);
        }

        [Test]
        public void EnterRoomDeathBossSequence_MenuPauseFreezesElapsedAndResumesCleanlyWithoutEarlyExit()
        {
            EncounterRig rig = CreateEncounterRig(includeDeathBoss: true, maxBossHealth: 1000);
            int pausedCalls = 0;

            var seq = new EnterRoomDeathBossSequence();
            var settings = new EnterRoomDeathBossSequence.Settings
            {
                ActivePhase = rig.DeathBoss,
                BossTransform = rig.DeathBoss.transform,
                DeathBossController = rig.DeathBoss,
                Player = rig.Player.Controller,
                PlayerInput = rig.Player.Input,
                Bounds = rig.Bounds,
                LeftArenaWall = rig.LeftWall,
                RightArenaWall = rig.RightWall,
                LockBossDoor = rig.Encounter.LockBossDoor,
                BossHealthBarHud = rig.BossHud,
                BossTitleCanvasGroup = rig.TitleCanvasGroup,
                CameraFollow = rig.CameraFollow,
                HitStop = rig.HitStop,
                ShadowBackground = rig.ShadowBackground,
                ShadowForeground = rig.ShadowForeground,
                StartBossMusic = _ => { },
                UnscaledDeltaTimeProvider = () => 0.1f,
                WaitUnscaled = (_, ct) =>
                {
                    ct.ThrowIfCancellationRequested();
                    // Hold menu pause for 10 ticks at start -> sequence must NOT advance until unpaused
                    if (pausedCalls < 10)
                    {
                        pausedCalls++;
                        if (pausedCalls == 10)
                        {
                            rig.HitStop.SetMenuPaused(false);
                        }
                    }

                    return BossUnscaledWait.Completed();
                }
            };

            rig.HitStop.SetMenuPaused(true);
            bool ok = seq.RunAsync(settings, CancellationToken.None).GetAwaiter().GetResult();

            Assert.IsTrue(ok);
            Assert.AreEqual(10, pausedCalls, "Sequence must wait through all menu-paused ticks before advancing.");
            Assert.IsTrue(seq.PlayedSequentialShadows, "After unpausing, full sequential shadows must still complete.");
            Assert.IsTrue(seq.PlayedArrivalScream, "After unpausing, arrival scream stinger must still complete.");
            Assert.IsFalse(rig.HitStop.IsMenuPaused);
        }

        private sealed class EncounterRig
        {
            public BossDeathPlayerTestHarness Player;
            public RunSession RunSession;
            public CameraFollow2D CameraFollow;
            public HitStop HitStop;
            public DeathArenaBounds Bounds;
            public DeathArenaWall LeftWall;
            public DeathArenaWall RightWall;
            public DeathArenaWall BossDoorWall;
            public LevelExitTrigger ExitTrigger;
            public BoxCollider2D ExitCollider;
            public BossHealthBarHud BossHud;
            public BossScreenFadeOverlay FadeOverlay;
            public BossScreenFlashOverlay FlashOverlay;
            public CanvasGroup UltiDarknessOverlay;
            public GameObject UltiDarknessObject;
            public CanvasGroup TitleCanvasGroup;
            public Transform ShadowBackground;
            public Transform ShadowForeground;
            public BossDeathData Data;
            public DeathBossController DeathBoss;
            public BossEncounterController Encounter;
        }

        private EncounterRig CreateEncounterRig(bool includeDeathBoss, int maxBossHealth)
        {
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(-14f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");

            GameObject runGo = CreateObject("RunSession");
            RunSession runSession = runGo.AddComponent<RunSession>();
            BossDeathPlayerTestHarness.SetPrivateField(runSession, "_playerHealth", player.Health);
            runSession.InitializeForScene(RunSession.ThirdStagePath);
            BossDeathPlayerTestHarness.InvokePrivateMethod(runSession, "OnEnable");

            GameObject camGo = CreateObject("MainCamera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 7f;
            CameraFollow2D cameraFollow = camGo.AddComponent<CameraFollow2D>();
            BossDeathPlayerTestHarness.SetPrivateField(cameraFollow, "_target", player.PlayerGo.transform);
            BossDeathPlayerTestHarness.InvokePrivateMethod(cameraFollow, "Awake");
            BossDeathPlayerTestHarness.InvokePrivateMethod(cameraFollow, "Start");

            HitStop hitStop = CreateObject("HitStop").AddComponent<HitStop>();

            // Bounds markers
            GameObject boundsGo = CreateObject("DeathArenaBounds");
            DeathArenaBounds bounds = boundsGo.AddComponent<DeathArenaBounds>();
            Transform leftMarker = CreateMarker("ArenaLeft", new Vector2(-12.75f, 0f));
            Transform rightMarker = CreateMarker("ArenaRight", new Vector2(12.75f, 0f));
            Transform floorMarker = CreateMarker("Floor", new Vector2(0f, 0f));
            Transform ceilingMarker = CreateMarker("Ceiling", new Vector2(0f, 15f));
            Transform bossSpot = CreateMarker("BossSpot", new Vector2(4.5f, 3.5f));
            Transform entranceSpawn = CreateMarker("EntranceSpawn", new Vector2(-16.5f, 0f));
            Transform entranceDropTop = CreateMarker("EntranceDropTop", new Vector2(-16.5f, 12f));
            GameObject roomTriggerGo = CreateObject("RoomDeathTrigger");
            BoxCollider2D roomTrigger = roomTriggerGo.AddComponent<BoxCollider2D>();
            roomTrigger.isTrigger = true;
            bounds.Configure(leftMarker, rightMarker, floorMarker, ceilingMarker, bossSpot, entranceSpawn, entranceDropTop, Array.Empty<Transform>(), roomTrigger);

            // Arena walls & BossDoor + DAExit
            DeathArenaWall leftWall = CreateWall("LeftArenaWall");
            DeathArenaWall rightWall = CreateWall("RightArenaWall");
            DeathArenaWall bossDoorWall = CreateWall("BossDoor");

            GameObject exitGo = CreateObject("DAExit");
            LevelExitTrigger exitTrigger = exitGo.AddComponent<LevelExitTrigger>();
            exitTrigger.Configure(runSession);
            BoxCollider2D exitCollider = exitGo.GetComponent<BoxCollider2D>();
            exitCollider.isTrigger = true;

            // Boss HUD & Overlays
            GameObject hudGo = CreateUiObject("BossHealthBarHud");
            CanvasGroup hudGroup = hudGo.AddComponent<CanvasGroup>();
            RectTransform fillRect = CreateUiObject("Fill").GetComponent<RectTransform>();
            RectTransform trailRect = CreateUiObject("Trail").GetComponent<RectTransform>();
            Text nameText = CreateUiObject("NameText").AddComponent<Text>();
            Text valueText = CreateUiObject("ValueText").AddComponent<Text>();
            BossHealthBarHud bossHud = hudGo.AddComponent<BossHealthBarHud>();
            bossHud.Configure(hudGroup, fillRect, trailRect, nameText, valueText);

            GameObject fadeGo = CreateUiObject("BossScreenFadeOverlay");
            CanvasGroup fadeGroup = fadeGo.AddComponent<CanvasGroup>();
            BossScreenFadeOverlay fadeOverlay = fadeGo.AddComponent<BossScreenFadeOverlay>();
            fadeOverlay.Configure(fadeGroup);
            fadeOverlay.SetHitStop(hitStop);

            GameObject flashGo = CreateUiObject("BossScreenFlashOverlay");
            Image flashImage = flashGo.AddComponent<Image>();
            CanvasGroup flashGroup = flashGo.AddComponent<CanvasGroup>();
            BossScreenFlashOverlay flashOverlay = flashGo.AddComponent<BossScreenFlashOverlay>();
            flashOverlay.Configure(flashImage, flashGroup);

            GameObject ultiDarknessGo = CreateUiObject("UltiDarkness");
            CanvasGroup ultiDarknessOverlay = ultiDarknessGo.AddComponent<CanvasGroup>();
            ultiDarknessOverlay.alpha = 0f;
            ultiDarknessGo.SetActive(false);

            GameObject titleGo = CreateUiObject("BossTitleCard");
            CanvasGroup titleGroup = titleGo.AddComponent<CanvasGroup>();
            titleGroup.alpha = 0f;

            Transform shadowBg = CreateObject("AdeleShadow_background").transform;
            Transform shadowFg = CreateObject("AdeleShadow_foreground").transform;

            BossDeathData data = ScriptableObject.CreateInstance<BossDeathData>();
            _created.Add(data);
            BossDeathPlayerTestHarness.SetPrivateField(data, "_maxHealth", maxBossHealth);

            DeathBossController deathBoss = null;
            if (includeDeathBoss)
            {
                GameObject bossGo = CreateObject("Boss_Death");
                bossGo.transform.position = new Vector3(bossSpot.position.x, bossSpot.position.y, 0f);
                deathBoss = bossGo.AddComponent<DeathBossController>();
                deathBoss.AutoStepInUnityLifecycle = false;
                deathBoss.InitializeForTests(data, bounds, player.Controller);
            }

            GameObject encounterGo = CreateObject("BossEncounterController");
            BossEncounterController encounter = encounterGo.AddComponent<BossEncounterController>();
            encounter.Configure(
                runSession: runSession,
                player: player.Controller,
                bounds: bounds,
                bossHealthBarHud: bossHud,
                fadeOverlay: fadeOverlay,
                flashOverlay: flashOverlay,
                cameraFollow: cameraFollow,
                hitStop: hitStop,
                leftArenaWall: leftWall,
                rightArenaWall: rightWall,
                bossDoorWall: bossDoorWall,
                exitTrigger: exitTrigger,
                ultiDarknessOverlay: ultiDarknessOverlay,
                ultiDarknessObject: ultiDarknessGo,
                bossTitleCanvasGroup: titleGroup,
                shadowBackground: shadowBg,
                shadowForeground: shadowFg,
                data: data,
                playerInput: player.Input);

            if (deathBoss != null)
            {
                encounter.SetPhases(new IBossPhase[] { deathBoss });
            }

            return new EncounterRig
            {
                Player = player,
                RunSession = runSession,
                CameraFollow = cameraFollow,
                HitStop = hitStop,
                Bounds = bounds,
                LeftWall = leftWall,
                RightWall = rightWall,
                BossDoorWall = bossDoorWall,
                ExitTrigger = exitTrigger,
                ExitCollider = exitCollider,
                BossHud = bossHud,
                FadeOverlay = fadeOverlay,
                FlashOverlay = flashOverlay,
                UltiDarknessOverlay = ultiDarknessOverlay,
                UltiDarknessObject = ultiDarknessGo,
                TitleCanvasGroup = titleGroup,
                ShadowBackground = shadowBg,
                ShadowForeground = shadowFg,
                Data = data,
                DeathBoss = deathBoss,
                Encounter = encounter
            };
        }

        private GameObject CreateObject(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            return go;
        }

        private GameObject CreateUiObject(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(_root.transform, false);
            return go;
        }

        private Transform CreateMarker(string name, Vector2 position)
        {
            GameObject go = CreateObject(name);
            go.transform.position = new Vector3(position.x, position.y, 0f);
            return go.transform;
        }

        private DeathArenaWall CreateWall(string name)
        {
            GameObject wallGo = CreateObject(name);
            BoxCollider2D col = wallGo.AddComponent<BoxCollider2D>();
            Transform visual = CreateObject($"{name}_Visual").transform;
            visual.SetParent(wallGo.transform, false);
            DeathArenaWall wall = wallGo.AddComponent<DeathArenaWall>();
            wall.Configure(col, visual);
            wall.Open();
            return wall;
        }

        private FakeBossPhase CreateFakePhase(string phaseId, string displayName, int maxHealth)
        {
            GameObject go = CreateObject($"FakePhase_{phaseId}");
            Health health = go.AddComponent<Health>();
            health.Initialize(maxHealth, invulnerabilityAfterHit: 0f);
            return new FakeBossPhase(phaseId, displayName, health);
        }

        private sealed class FakeBossPhase : IBossPhase
        {
            public string PhaseId { get; }
            public string DisplayName { get; }
            public Health Health { get; }
            public int PrepareForIntroCount { get; private set; }
            public int BeginCombatCount { get; private set; }
            public int DefeatSequenceCount { get; private set; }
            public int AbortCount { get; private set; }

            public event Action<IBossPhase> PhaseCompleted;

            public FakeBossPhase(string phaseId, string displayName, Health health)
            {
                PhaseId = phaseId;
                DisplayName = displayName;
                Health = health;
            }

            public void PrepareForIntro() => PrepareForIntroCount++;
            public void BeginCombat() => BeginCombatCount++;

            public Awaitable RunDefeatSequenceAsync(CancellationToken ct)
            {
                ct.ThrowIfCancellationRequested();
                DefeatSequenceCount++;
                return BossUnscaledWait.Completed();
            }

            public void AbortAndCleanup() => AbortCount++;
            public void RaisePhaseCompleted() => PhaseCompleted?.Invoke(this);
        }

        private sealed class FakeSoulOrbVisual : ISoulOrbVisual
        {
            public GameObject GameObject { get; }

            public FakeSoulOrbVisual(GameObject go) => GameObject = go;
            public void ConfigureOrb(int slotIndex, int totalSlots, Vector2 spawnPos, Vector2 bossCenterPos, BossDeathData data) { }
            public void UpdateSlotCount(int slotIndex, int totalSlots) { }
            public void BeginSpiral(float spiralDurationSeconds) { }
            public void TickOrb(float dt, Vector2 bossCenterPos, Vector2 chestWorldPos) { }
        }
    }
}
