using System;
using System.Collections.Generic;
using System.Threading;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.RunFlow;
using NUnit.Framework;
using UnityEditor;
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
            MenuPauseState.ResetForDomainReload();
            CombatAudioHub.SetUnscaledClockOverrideForTests(null);
            RunSession.ClearContinuation();
            MinimapHud.SetSequenceBlocked(false);
            DarkFantasyHud.SetVisible(true);
            BossDamagePopup.ClearPoolForTests();
            AudioSettingsService.SetVoDuckNormalized(0f);
            Time.timeScale = 1f;
        }

        [TearDown]
        public void TearDown()
        {
            MenuPauseState.ResetForDomainReload();
            CombatAudioHub.SetUnscaledClockOverrideForTests(null);
            RunSession.ClearContinuation();
            MinimapHud.SetSequenceBlocked(false);
            DarkFantasyHud.SetVisible(true);
            BossDamagePopup.ClearPoolForTests();
            AudioSettingsService.SetVoDuckNormalized(0f);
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
                foreach (DeathPhase2Controller p2 in _root.GetComponentsInChildren<DeathPhase2Controller>(true))
                {
                    p2?.Context?.Pools?.Dispose();
                }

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
            Assert.IsFalse(DarkFantasyHud.IsVisible, "Dead player abort must NEVER resurrect hidden DarkFantasyHud.");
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
                deathArenaBuildIndex: 3);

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
            Assert.AreEqual(3, loadedIndex);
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

        [Test]
        public void FakeVictoryExitAmbush_UnlocksDoorWithoutExit_AppliesRemnantOnTriggerOrAutoSweep_AndRunsPhase2ToTrueVictory()
        {
            EncounterRig rig = CreateEncounterRig(includeDeathBoss: false, maxBossHealth: 1000);
            GameObject ambushGo = CreateObject("Phase2AmbushTrigger");
            ambushGo.transform.position = new Vector3(11.25f, 7.50f, 0f);
            BoxCollider2D ambushTrigger = ambushGo.AddComponent<BoxCollider2D>();
            ambushTrigger.isTrigger = true;
            ambushTrigger.size = new Vector2(2.50f, 15.00f);

            BossDeathPhase2Data phase2Data = ScriptableObject.CreateInstance<BossDeathPhase2Data>();
            _created.Add(phase2Data);
            DeathArenaSkyRig skyRig = CreateObject("SkyRig").AddComponent<DeathArenaSkyRig>();
            AudioSource overdriveSrc = CreateObject("OverdriveMusic").AddComponent<AudioSource>();
            AudioSource voSrc = CreateObject("BossVo").AddComponent<AudioSource>();

            rig.Encounter.Configure(
                runSession: rig.RunSession,
                player: rig.Player.Controller,
                bounds: rig.Bounds,
                bossHealthBarHud: rig.BossHud,
                fadeOverlay: rig.FadeOverlay,
                flashOverlay: rig.FlashOverlay,
                cameraFollow: rig.CameraFollow,
                hitStop: rig.HitStop,
                leftArenaWall: rig.LeftWall,
                rightArenaWall: rig.RightWall,
                bossDoorWall: rig.BossDoorWall,
                bossDoorCollider: rig.BossDoorWall.WallCollider,
                exitTrigger: rig.ExitTrigger,
                ultiDarknessOverlay: rig.UltiDarknessOverlay,
                ultiDarknessObject: rig.UltiDarknessObject,
                bossTitleCanvasGroup: rig.TitleCanvasGroup,
                shadowBackground: rig.ShadowBackground,
                shadowForeground: rig.ShadowForeground,
                data: rig.Data,
                playerInput: rig.Player.Input,
                phaseHandoffMode: EncounterPhaseHandoffMode.FakeVictoryExitAmbush,
                phase2AmbushTrigger: ambushTrigger,
                musicOverdriveSource: overdriveSrc,
                voSource: voSrc,
                skyRig: skyRig,
                phase2Data: phase2Data);

            FakeDefeatInfoBossPhase phase1 = CreateFakeDefeatInfoPhase("death-phase-1", "Death", 1000);
            FakeDefeatInfoBossPhase phase2 = CreateFakeDefeatInfoPhase("death-phase-2", "DEATH, STORM-CROWNED", 1750);
            phase2.PlayedWinJingle = true;

            var pendingSequenceE = new AwaitableCompletionSource();
            int handoffCalls = 0;
            rig.Encounter.PhaseTransitionSequence = (_, _, ct) =>
            {
                handoffCalls++;
                ct.Register(() => pendingSequenceE.TrySetCanceled());
                return pendingSequenceE.Awaitable;
            };

            int lureEvents = 0;
            int remnantEvents = 0;
            rig.Encounter.FakeVictoryLureEntered += () => lureEvents++;
            rig.Encounter.VitalityRemnantGranted += () => remnantEvents++;

            Assert.IsFalse(ambushTrigger.enabled, "Ambush trigger must stay disarmed before Phase 1 defeat.");
            rig.Encounter.SetPhases(new IBossPhase[] { phase1, phase2 });
            rig.Encounter.StartEncounter();
            rig.LeftWall.Close(animate: false);
            rig.RightWall.Close(animate: false);
            Assert.AreEqual(BossEncounterState.Fighting, rig.Encounter.State);

            // Spend player resources before Phase 1 ends: 0/3 flasks, 40/100 HP, 1 arrow fired.
            rig.Player.Controller.Flasks.UpgradeCapacityTo(PlayerFlaskInventory.UpgradedMaxFlasks);
            for (int i = 0; i < 3; i++)
            {
                rig.Player.Health.TakeDamage(new DamageInfo(20, -1, 0f, 0f, false, _root));
                Assert.IsTrue(rig.Player.Controller.Flasks.TryStartDrink(false));
                Assert.IsTrue(rig.Player.Controller.Flasks.TickDrink(PlayerFlaskInventory.DrinkDurationSeconds));
            }
            Assert.AreEqual(0, rig.Player.Controller.Flasks.CurrentFlasks);
            Assert.IsTrue(rig.Player.Health.TakeDamage(new DamageInfo(60, -1, 0f, 0f, false, _root)));
            Assert.AreEqual(40, rig.Player.Health.Current);
            PlayerBow bow = rig.Player.Controller.Context.Bow;
            Assert.IsTrue(bow.TryFire(Vector2.zero, 1, false, bow.Data.GetShot(0)));
            Assert.AreEqual(bow.Data.AmmoCapacity - 1, bow.Ammo);

            // Complete Phase 1 -> FakeVictoryLure (doors/walls open, DAExit disabled, remnant armed).
            phase1.RaisePhaseCompleted();

            Assert.AreEqual(1, phase1.DefeatSequenceCount);
            Assert.AreEqual(1, lureEvents);
            Assert.AreEqual(BossEncounterState.FakeVictoryLure, rig.Encounter.State);
            Assert.IsTrue(rig.Encounter.IsFakeVictoryDoorUnlocked);
            Assert.IsTrue(rig.Encounter.IsVitalityRemnantAvailable);
            Assert.IsFalse(rig.Encounter.VitalityRemnantCollected);
            Assert.IsFalse(rig.Encounter.IsExitUnlocked);
            Assert.IsFalse(rig.ExitCollider.enabled, "DAExit collider MUST stay disabled during FakeVictoryLure.");
            Assert.IsTrue(ambushTrigger.enabled, "Phase2AmbushTrigger must arm on FakeVictoryLure.");
            Assert.IsFalse(rig.LeftWall.IsClosed);
            Assert.IsFalse(rig.RightWall.IsClosed);
            Assert.IsFalse(rig.BossDoorWall.IsClosed);
            Assert.IsFalse(rig.BossHud.IsVisible);
            Assert.IsFalse(rig.Player.Controller.IsInScriptedSequence);
            Assert.IsFalse(rig.Player.Controller.IsInForcedLock);

            // Negative control: moving player to exit coordinate x=21.2u without Update() ambush keeps DAExit locked.
            rig.Player.Controller.TeleportTo(new Vector2(21.2f, 0f), 1);
            Assert.IsFalse(rig.ExitCollider.enabled, "DAExit must remain hard-disabled at x=21.2u during FakeVictoryLure.");
            Assert.IsFalse(rig.RunSession.IsCompleted, "Touching exit zone during FakeVictoryLure must NEVER complete the run.");

            // X-sweep anti-tunneling in Update() catches player at x=21.2u, clamps <= +11.60u, auto-collects remnant, slams walls/door.
            BossDeathPlayerTestHarness.InvokePrivateMethod(rig.Encounter, "Update");

            Assert.AreEqual(1, handoffCalls);
            Assert.AreEqual(BossEncounterState.Phase2Awakening, rig.Encounter.State);
            Assert.LessOrEqual(rig.Player.PlayerGo.transform.position.x, BossEncounterController.AmbushHeroClampMaxX + 1e-4f,
                "Ambush trigger must clamp Hero X <= +11.60u before RightArenaWall slams shut.");
            Assert.IsFalse(ambushTrigger.enabled, "Ambush trigger must disarm immediately once triggered.");
            Assert.IsFalse(rig.Encounter.IsFakeVictoryDoorUnlocked);
            Assert.IsTrue(rig.LeftWall.IsClosed);
            Assert.IsTrue(rig.RightWall.IsClosed);
            Assert.IsTrue(rig.BossDoorWall.IsClosed);
            Assert.IsFalse(rig.ExitCollider.enabled);

            // Verify auto-applied Vitality Remnant (Round 2: +1 flask -> 1/3, +20% MaxHP -> 60/100, Bow arrows recalled) & idempotency.
            Assert.AreEqual(1, remnantEvents);
            Assert.IsTrue(rig.Encounter.VitalityRemnantCollected);
            Assert.IsFalse(rig.Encounter.IsVitalityRemnantAvailable);
            Assert.AreEqual(1, rig.Player.Controller.Flasks.CurrentFlasks);
            Assert.AreEqual(60, rig.Player.Health.Current);
            Assert.AreEqual(bow.Data.AmmoCapacity, bow.Ammo);
            Assert.IsFalse(rig.Encounter.TryCollectVitalityRemnant(), "Vitality Remnant must be single-grant idempotent.");
            Assert.AreEqual(1, rig.Player.Controller.Flasks.CurrentFlasks);
            Assert.AreEqual(60, rig.Player.Health.Current);

            // Finish Sequence E -> enters Phase 2 Fighting and rebinds BossHud.
            pendingSequenceE.TrySetResult();

            Assert.AreEqual(BossEncounterState.Fighting, rig.Encounter.State);
            Assert.AreEqual(1, rig.Encounter.CurrentPhaseIndex);
            Assert.AreSame(phase2, rig.Encounter.ActivePhase);
            Assert.AreEqual(1, phase2.BeginCombatCount);
            Assert.AreSame(phase2.Health, rig.BossHud.BoundHealth);
            Assert.AreEqual("DEATH, STORM-CROWNED", rig.BossHud.DisplayName);
            Assert.IsTrue(rig.BossHud.IsVisible);

            // Complete Phase 2 -> respects IBossDefeatSequenceInfo.PlayedWinJingle, unlocks real DAExit, completes run on exit.
            phase2.RaisePhaseCompleted();

            Assert.AreEqual(1, phase2.DefeatSequenceCount);
            Assert.IsFalse(rig.Encounter.LastVictoryJinglePlayedByController,
                "Controller must inspect IBossDefeatSequenceInfo.PlayedWinJingle to skip duplicate jingle.");
            Assert.AreEqual(BossEncounterState.Completed, rig.Encounter.State);
            Assert.IsTrue(rig.Encounter.IsExitUnlocked);
            Assert.IsTrue(rig.ExitCollider.enabled);
            Assert.IsFalse(rig.RunSession.IsCompleted);

            BossDeathPlayerTestHarness.InvokePrivateMethod(rig.ExitTrigger, "OnTriggerEnter2D", rig.Player.Collider);
            Assert.IsTrue(rig.RunSession.IsCompleted, "Entering unlocked DAExit after Phase 2 must complete run.");
        }

        [Test]
        public void FakeVictoryExitAmbush_StandaloneSinglePhaseNegativeControl_NeverEntersLureAndUnlocksExit()
        {
            EncounterRig rig = CreateEncounterRig(includeDeathBoss: false, maxBossHealth: 1000);
            GameObject ambushGo = CreateObject("StandaloneAmbush");
            BoxCollider2D ambushTrigger = ambushGo.AddComponent<BoxCollider2D>();
            rig.Encounter.Configure(
                runSession: rig.RunSession,
                player: rig.Player.Controller,
                bounds: rig.Bounds,
                bossHealthBarHud: rig.BossHud,
                fadeOverlay: rig.FadeOverlay,
                flashOverlay: rig.FlashOverlay,
                cameraFollow: rig.CameraFollow,
                hitStop: rig.HitStop,
                leftArenaWall: rig.LeftWall,
                rightArenaWall: rig.RightWall,
                bossDoorWall: rig.BossDoorWall,
                bossDoorCollider: rig.BossDoorWall.WallCollider,
                exitTrigger: rig.ExitTrigger,
                phaseHandoffMode: EncounterPhaseHandoffMode.FakeVictoryExitAmbush,
                phase2AmbushTrigger: ambushTrigger);

            FakeDefeatInfoBossPhase soloPhase = CreateFakeDefeatInfoPhase("death-phase-1", "Death", 1000);
            soloPhase.WasSkipped = true;
            rig.Encounter.SetPhases(new IBossPhase[] { soloPhase });
            rig.Encounter.StartEncounter();
            rig.CameraFollow.BeginFocusOverride(new Vector2(2f, 2f), 0.5f);
            rig.HitStop.Slow(0.5f, 0.35f);

            soloPhase.RaisePhaseCompleted();

            Assert.AreEqual(BossEncounterState.Completed, rig.Encounter.State);
            Assert.IsFalse(rig.Encounter.IsFakeVictoryDoorUnlocked);
            Assert.IsFalse(ambushTrigger.enabled);
            Assert.IsTrue(rig.Encounter.IsExitUnlocked);
            Assert.IsTrue(rig.ExitCollider.enabled);
            Assert.IsFalse(rig.CameraFollow.IsFocusOverrideActive, "IBossDefeatSequenceInfo.WasSkipped must snap camera immediately.");
            Assert.AreEqual(1f, Time.timeScale, 1e-4f, "IBossDefeatSequenceInfo.WasSkipped must restore non-menu Time.timeScale.");
        }

        [Test]
        public void AbortAndCleanup_DuringFakeVictoryLure_ClearsTriggerAudioSkyCameraHudAndPreservesMenuPause()
        {
            EncounterRig rig = CreateEncounterRig(includeDeathBoss: false, maxBossHealth: 1000);
            GameObject ambushGo = CreateObject("AbortAmbushTrigger");
            BoxCollider2D ambushTrigger = ambushGo.AddComponent<BoxCollider2D>();
            DeathArenaSkyRig skyRig = CreateObject("AbortSkyRig").AddComponent<DeathArenaSkyRig>();
            Transform cloudLayer = CreateObject("cloud0").transform;
            cloudLayer.SetParent(skyRig.transform, false);
            SpriteRenderer cloudSr = cloudLayer.gameObject.AddComponent<SpriteRenderer>();
            skyRig.Configure(skyRig.transform);
            skyRig.SetEclipseState(2.3f, new Color(0.8f, 0.25f, 0.25f, 1f));

            AudioSource overdriveSrc = CreateObject("AbortOverdrive").AddComponent<AudioSource>();
            AudioSource voSrc = CreateObject("AbortVo").AddComponent<AudioSource>();

            rig.Encounter.Configure(
                runSession: rig.RunSession,
                player: rig.Player.Controller,
                bounds: rig.Bounds,
                bossHealthBarHud: rig.BossHud,
                fadeOverlay: rig.FadeOverlay,
                flashOverlay: rig.FlashOverlay,
                cameraFollow: rig.CameraFollow,
                hitStop: rig.HitStop,
                leftArenaWall: rig.LeftWall,
                rightArenaWall: rig.RightWall,
                bossDoorWall: rig.BossDoorWall,
                bossDoorCollider: rig.BossDoorWall.WallCollider,
                exitTrigger: rig.ExitTrigger,
                phaseHandoffMode: EncounterPhaseHandoffMode.FakeVictoryExitAmbush,
                phase2AmbushTrigger: ambushTrigger,
                musicOverdriveSource: overdriveSrc,
                voSource: voSrc,
                skyRig: skyRig);

            FakeDefeatInfoBossPhase phase1 = CreateFakeDefeatInfoPhase("p1", "Death", 1000);
            FakeDefeatInfoBossPhase phase2 = CreateFakeDefeatInfoPhase("p2", "DEATH, STORM-CROWNED", 1750);
            rig.Encounter.SetPhases(new IBossPhase[] { phase1, phase2 });
            rig.Encounter.StartEncounter();
            phase1.RaisePhaseCompleted();

            Assert.AreEqual(BossEncounterState.FakeVictoryLure, rig.Encounter.State);
            Assert.IsTrue(ambushTrigger.enabled);
            AudioSettingsService.SetVoDuckNormalized(1f);
            rig.CameraFollow.SetCombatOrthoMultiplier(1.12f, 0f);
            rig.BossHud.SetPhaseTheme(Color.red, Color.yellow);
            rig.HitStop.SetMenuPaused(true);
            Assert.AreEqual(0f, Time.timeScale, 1e-5f);

            rig.Encounter.AbortAndCleanup();

            Assert.AreEqual(BossEncounterState.Aborted, rig.Encounter.State);
            Assert.IsFalse(ambushTrigger.enabled);
            Assert.IsFalse(rig.Encounter.IsFakeVictoryDoorUnlocked);
            Assert.IsFalse(rig.Encounter.IsVitalityRemnantAvailable);
            Assert.IsFalse(rig.Encounter.IsExitUnlocked);
            Assert.IsFalse(rig.ExitCollider.enabled);
            Assert.AreEqual(0f, AudioSettingsService.VoDuckNormalized, 1e-5f);
            Assert.AreEqual(1f, skyRig.EclipseSpeedMultiplier, 1e-5f);
            Assert.IsFalse(skyRig.HasEclipseTint);
            Assert.AreEqual(Color.white, cloudSr.color);
            Assert.AreEqual(1f, rig.CameraFollow.CombatOrthoMultiplier, 1e-5f);
            Assert.AreEqual(0f, Time.timeScale, 1e-5f, "AbortAndCleanup must preserve active menu pause.");
            rig.HitStop.SetMenuPaused(false);
        }

        [Test]
        public void DeathArenaSkyRig_SetEclipseStateAndReset_ScalesSpeedNonCompoundingAndRestoresTintZeroAlloc()
        {
            GameObject rigGo = CreateObject("SkyRigTest");
            DeathArenaSkyRig skyRig = rigGo.AddComponent<DeathArenaSkyRig>();
            Transform vortex = CreateObject("vortex").transform;
            vortex.SetParent(rigGo.transform, false);
            SpriteRenderer sr = vortex.gameObject.AddComponent<SpriteRenderer>();
            Color baseColor = new Color(0.5f, 0.7f, 0.9f, 0.8f);
            sr.color = baseColor;

            skyRig.Configure(rigGo.transform, new[]
            {
                new DeathArenaSkyRig.RotatingLayer { Target = vortex, DegreesPerSecond = 10f }
            });

            skyRig.SetEclipseState(1.8f, new Color(0.8f, 0.4f, 0.5f, 1f));
            skyRig.SetEclipseState(2.3f, new Color(1f, 0.5f, 0.5f, 1f));
            skyRig.Tick(1f);

            Assert.AreEqual(2.3f, skyRig.EclipseSpeedMultiplier, 1e-4f);
            Assert.AreEqual(23f, vortex.localEulerAngles.z, 0.05f, "Speed multiplier must scale base speed, not compound.");
            Assert.AreEqual(baseColor.r * 1f, sr.color.r, 1e-4f);
            Assert.AreEqual(baseColor.g * 0.5f, sr.color.g, 1e-4f);
            Assert.AreEqual(baseColor.a, sr.color.a, 1e-4f);

            skyRig.ResetEclipseImmediate();
            Assert.AreEqual(1f, skyRig.EclipseSpeedMultiplier, 1e-4f);
            Assert.IsFalse(skyRig.HasEclipseTint);
            Assert.AreEqual(baseColor, sr.color);
            skyRig.Tick(1f);
            Assert.AreEqual(33f, vortex.localEulerAngles.z, 0.05f);
        }

        [Test]
        public void BossHealthBarHud_PhaseThemeAndRefillFraction_HandleZeroNaNAndResetCleanly()
        {
            GameObject hudGo = CreateUiObject("Phase2BossHud");
            CanvasGroup group = hudGo.AddComponent<CanvasGroup>();
            GameObject fillGo = CreateUiObject("Fill");
            fillGo.transform.SetParent(hudGo.transform, false);
            RectTransform fillRect = fillGo.GetComponent<RectTransform>();
            Image fillImage = fillGo.AddComponent<Image>();
            Color defaultFillColor = new Color(0.75f, 0.12f, 0.18f, 1f);
            fillImage.color = defaultFillColor;

            GameObject trailGo = CreateUiObject("Trail");
            trailGo.transform.SetParent(hudGo.transform, false);
            RectTransform trailRect = trailGo.GetComponent<RectTransform>();
            Image trailImage = trailGo.AddComponent<Image>();
            Color defaultTrailColor = new Color(0.95f, 0.5f, 0.2f, 1f);
            trailImage.color = defaultTrailColor;

            Text nameText = CreateUiObject("Name").AddComponent<Text>();
            Text valueText = CreateUiObject("Value").AddComponent<Text>();
            BossHealthBarHud hud = hudGo.AddComponent<BossHealthBarHud>();
            hud.Configure(group, fillRect, trailRect, nameText, valueText);

            Health bossHp = CreateObject("Phase2Health").AddComponent<Health>();
            bossHp.Initialize(1750, 0f);

            Color p2Fill = new Color(0.95f, 0.65f, 0.1f, 1f);
            Color p2Trail = new Color(0.85f, 0.15f, 0.25f, 1f);
            hud.SetPhaseTheme(p2Fill, p2Trail);
            hud.Bind(bossHp, "DEATH, STORM-CROWNED");
            Assert.AreEqual(p2Fill, fillImage.color);
            Assert.AreEqual(p2Trail, trailImage.color);

            hud.SetRefillFraction(0f);
            Assert.AreEqual(0f, hud.CurrentFillFraction, 1e-5f);
            Assert.AreEqual(0f, fillRect.anchorMax.x, 1e-5f);
            Assert.IsFalse(fillImage.enabled, "Zero fraction must disable fill Image to prevent 9-slice border pinch.");
            Assert.AreEqual("0 / 1750", valueText.text);

            hud.SetRefillFraction(0.5f);
            Assert.AreEqual(0.5f, hud.CurrentFillFraction, 1e-5f);
            Assert.AreEqual(0.5f, fillRect.anchorMax.x, 1e-5f);
            Assert.IsTrue(fillImage.enabled);
            Assert.AreEqual("875 / 1750", valueText.text);

            hud.SetRefillFraction(float.NaN);
            Assert.AreEqual(0f, hud.CurrentFillFraction, 1e-5f);
            Assert.IsFalse(fillImage.enabled);

            hud.SetRefillFraction(1.4f);
            Assert.AreEqual(1f, hud.CurrentFillFraction, 1e-5f);
            Assert.IsTrue(fillImage.enabled);
            Assert.AreEqual("1750 / 1750", valueText.text);

            hud.ResetPhaseTheme();
            Assert.AreEqual(defaultFillColor, fillImage.color);
            Assert.AreEqual(defaultTrailColor, trailImage.color);
        }

        [Test]
        public void OnPlayerDied_DuringFakeVictoryTransitionFinalDefeatOrMutualKill_NeverResurrectsHudOrInput()
        {
            // Case A: Player dies mid-FakeVictoryLure -> Phase 2 Awakening handoff
            {
                EncounterRig rig = CreateEncounterRig(includeDeathBoss: false, maxBossHealth: 1000);
                GameObject ambushGo = CreateObject("Em01AmbushA");
                ambushGo.transform.position = new Vector3(11.25f, 7.5f, 0f);
                BoxCollider2D ambushCol = ambushGo.AddComponent<BoxCollider2D>();
                ambushCol.isTrigger = true;
                ambushCol.size = new Vector2(2.5f, 15f);

                rig.Encounter.Configure(
                    runSession: rig.RunSession,
                    player: rig.Player.Controller,
                    bounds: rig.Bounds,
                    bossHealthBarHud: rig.BossHud,
                    fadeOverlay: rig.FadeOverlay,
                    flashOverlay: rig.FlashOverlay,
                    cameraFollow: rig.CameraFollow,
                    hitStop: rig.HitStop,
                    leftArenaWall: rig.LeftWall,
                    rightArenaWall: rig.RightWall,
                    bossDoorWall: rig.BossDoorWall,
                    bossDoorCollider: rig.BossDoorWall.WallCollider,
                    exitTrigger: rig.ExitTrigger,
                    data: rig.Data,
                    playerInput: rig.Player.Input,
                    phaseHandoffMode: EncounterPhaseHandoffMode.FakeVictoryExitAmbush,
                    phase2AmbushTrigger: ambushCol);

                FakeDefeatInfoBossPhase phase1 = CreateFakeDefeatInfoPhase("em01-p1", "Death", 1000);
                FakeDefeatInfoBossPhase phase2 = CreateFakeDefeatInfoPhase("em01-p2", "DEATH, STORM-CROWNED", 1750);
                var pendingTransition = new AwaitableCompletionSource();
                rig.Encounter.PhaseTransitionSequence = (_, _, ct) =>
                {
                    ct.Register(() => pendingTransition.TrySetCanceled());
                    return pendingTransition.Awaitable;
                };

                rig.Encounter.SetPhases(new IBossPhase[] { phase1, phase2 });
                rig.Encounter.StartEncounter();
                phase1.RaisePhaseCompleted();
                Assert.AreEqual(BossEncounterState.FakeVictoryLure, rig.Encounter.State);

                rig.Player.Controller.TeleportTo(new Vector2(12.0f, 0f), 1);
                BossDeathPlayerTestHarness.InvokePrivateMethod(rig.Encounter, "Update");
                Assert.AreEqual(BossEncounterState.Phase2Awakening, rig.Encounter.State);

                // Simulate DefeatScreen hiding HUD & disabling input as Player dies mid-transition
                DarkFantasyHud.SetVisible(false);
                rig.Player.Input.enabled = false;
                Assert.IsTrue(rig.Player.Health.TakeDamage(new DamageInfo(
                    999, -1, 0f, 0f, false, _root, bypassDamageFilter: true, bypassInvulnerability: true)));

                Assert.IsFalse(rig.Encounter.CanRestoreLivePlayerHudAndControl());
                Assert.AreEqual(BossEncounterState.Aborted, rig.Encounter.State);
                Assert.IsFalse(DarkFantasyHud.IsVisible, "Case A: Player death mid-Phase2Awakening must NEVER resurrect DarkFantasyHud.");
                Assert.IsFalse(rig.Player.Input.enabled, "Case A: Player death mid-Phase2Awakening must NEVER re-enable PlayerInputReader.");
            }

            // Case B: Player dies mid-Final Defeat sequence
            {
                EncounterRig rig = CreateEncounterRig(includeDeathBoss: true, maxBossHealth: 1000);
                var pendingDefeat = new AwaitableCompletionSource();
                rig.DeathBoss.DefeatSequenceRunner = ct =>
                {
                    ct.Register(() => pendingDefeat.TrySetCanceled());
                    return pendingDefeat.Awaitable;
                };

                rig.Encounter.StartEncounter();
                Assert.IsTrue(rig.DeathBoss.Health.TakeDamage(new DamageInfo(5000, 1, 0f, 0f, true, rig.Player.PlayerGo)));
                Assert.IsTrue(rig.Encounter.DefeatStarted);

                DarkFantasyHud.SetVisible(false);
                rig.Player.Input.enabled = false;
                Assert.IsTrue(rig.Player.Health.TakeDamage(new DamageInfo(
                    999, -1, 0f, 0f, false, _root, bypassDamageFilter: true, bypassInvulnerability: true)));

                Assert.IsFalse(rig.Encounter.CanRestoreLivePlayerHudAndControl());
                Assert.IsFalse(DarkFantasyHud.IsVisible, "Case B: Player death mid-FinalDefeat must NEVER resurrect DarkFantasyHud.");
                Assert.IsFalse(rig.Player.Input.enabled, "Case B: Player death mid-FinalDefeat must NEVER re-enable PlayerInputReader.");
                Assert.IsFalse(rig.Encounter.IsExitUnlocked);
            }

            // Case C: Mutual kill (Boss & Player die inside the same defeat completion frame) + DeathContext guard
            {
                EncounterRig rig = CreateEncounterRig(includeDeathBoss: true, maxBossHealth: 1000);
                rig.DeathBoss.DefeatSequenceRunner = _ =>
                {
                    DarkFantasyHud.SetVisible(false);
                    rig.Player.Input.enabled = false;
                    rig.Player.Health.TakeDamage(new DamageInfo(
                        999, -1, 0f, 0f, false, _root, bypassDamageFilter: true, bypassInvulnerability: true));
                    return BossUnscaledWait.Completed();
                };

                rig.Encounter.StartEncounter();
                Assert.IsTrue(rig.DeathBoss.Health.TakeDamage(new DamageInfo(5000, 1, 0f, 0f, true, rig.Player.PlayerGo)));

                Assert.IsFalse(rig.Encounter.CanRestoreLivePlayerHudAndControl());
                Assert.IsFalse(DarkFantasyHud.IsVisible, "Case C: Mutual kill must NEVER resurrect DarkFantasyHud.");
                Assert.IsFalse(rig.Player.Input.enabled, "Case C: Mutual kill must NEVER re-enable PlayerInputReader.");

                rig.DeathBoss.Context.RestoreCameraAndHud(snapCamera: true, restoreBossHud: false);
                Assert.IsFalse(DarkFantasyHud.IsVisible, "DeathContext.RestoreCameraAndHud must respect dead player HUD immunity.");
            }

            // Positive Control: Living player completes final defeat -> HUD and Input restore cleanly
            {
                EncounterRig liveRig = CreateEncounterRig(includeDeathBoss: true, maxBossHealth: 1000);
                liveRig.DeathBoss.DefeatSequenceRunner = _ => BossUnscaledWait.Completed();
                liveRig.Encounter.StartEncounter();
                DarkFantasyHud.SetVisible(false);

                Assert.IsTrue(liveRig.DeathBoss.Health.TakeDamage(new DamageInfo(5000, 1, 0f, 0f, true, liveRig.Player.PlayerGo)));

                Assert.IsTrue(liveRig.Encounter.CanRestoreLivePlayerHudAndControl());
                Assert.IsTrue(DarkFantasyHud.IsVisible, "Positive control: Living player completion must restore DarkFantasyHud.");
                Assert.IsTrue(liveRig.Player.Input.enabled, "Positive control: Living player completion must keep PlayerInputReader enabled.");
                Assert.IsTrue(liveRig.Encounter.IsExitUnlocked);
            }
        }

        [Test]
        public void BossEncounterUpdate_WhenMenuPaused_BlocksTriggers_FreezesFades_PausesVoSfx_AndKeepsMusicTransition()
        {
            // 1. Both _hitStop == null and non-null paths respect MenuPauseState.IsPaused
            EncounterRig rig = CreateEncounterRig(includeDeathBoss: true, maxBossHealth: 1000);
            GameObject ambushGo = CreateObject("Em02Ambush");
            ambushGo.transform.position = new Vector3(11.25f, 7.5f, 0f);
            BoxCollider2D ambushCol = ambushGo.AddComponent<BoxCollider2D>();
            ambushCol.isTrigger = true;
            ambushCol.size = new Vector2(2.5f, 15f);

            AudioSource introSrc = CreateObject("Em02IntroSrc").AddComponent<AudioSource>();
            AudioSource loopSrc = CreateObject("Em02LoopSrc").AddComponent<AudioSource>();
            AudioSource sfxSrc = CreateObject("Em02SfxSrc").AddComponent<AudioSource>();
            AudioSource voSrc = CreateObject("Em02VoSrc").AddComponent<AudioSource>();

            // Configure with _hitStop == null explicitly to test null-HitStop MenuPauseState authority
            rig.Encounter.Configure(
                runSession: rig.RunSession,
                player: rig.Player.Controller,
                bounds: rig.Bounds,
                bossHealthBarHud: rig.BossHud,
                fadeOverlay: rig.FadeOverlay,
                flashOverlay: rig.FlashOverlay,
                cameraFollow: rig.CameraFollow,
                hitStop: null,
                leftArenaWall: rig.LeftWall,
                rightArenaWall: rig.RightWall,
                bossDoorWall: rig.BossDoorWall,
                bossDoorCollider: rig.BossDoorWall.WallCollider,
                exitTrigger: rig.ExitTrigger,
                data: rig.Data,
                playerInput: rig.Player.Input,
                musicIntroSource: introSrc,
                musicLoopSource: loopSrc,
                sfxSource: sfxSrc,
                phaseHandoffMode: EncounterPhaseHandoffMode.FakeVictoryExitAmbush,
                phase2AmbushTrigger: ambushCol,
                voSource: voSrc);

            // A) Room Intro trigger blocked while MenuPauseState.IsPaused (with _hitStop == null)
            rig.Bounds.RoomDeathTrigger.transform.position = new Vector3(-4f, 0f, 0f);
            if (rig.Bounds.RoomDeathTrigger is BoxCollider2D roomBox)
            {
                roomBox.size = new Vector2(4f, 6f);
            }
            rig.Player.Controller.TeleportTo(new Vector2(-4f, 0f), 1);
            Physics2D.SyncTransforms();

            MenuPauseState.Acquire();
            Time.timeScale = 0f;
            BossDeathPlayerTestHarness.SetPrivateField(rig.Encounter, "_waitingForLoopTransition", true);

            BossDeathPlayerTestHarness.InvokePrivateMethod(rig.Encounter, "Update");

            Assert.IsFalse(rig.Encounter.EncounterStarted, "RoomDeathTrigger must NOT fire while MenuPauseState.IsPaused.");
            Assert.IsFalse(rig.Encounter.IsSequenceRunning);
            Assert.IsTrue(BossDeathPlayerTestHarness.GetPrivateField<bool>(rig.Encounter, "_wasMenuPaused"),
                "Update() must latch _wasMenuPaused and pause active cutscene VO/SFX sources.");
            Assert.IsFalse(BossDeathPlayerTestHarness.GetPrivateField<bool>(rig.Encounter, "_waitingForLoopTransition"),
                "UpdateMusicLoopTransition() must still run while menu-paused so music transitions never stall.");

            // ResetNonMenuHitStop(null) and DeathContext.CancelNonMenuHitStop() must keep Time.timeScale == 0f
            BossEncounterController.ResetNonMenuHitStop(null);
            Assert.AreEqual(0f, Time.timeScale, 1e-5f, "ResetNonMenuHitStop(null) must preserve MenuPauseState Time.timeScale == 0f.");
            rig.DeathBoss.Context.CancelNonMenuHitStop();
            Assert.AreEqual(0f, Time.timeScale, 1e-5f, "DeathContext.CancelNonMenuHitStop() must preserve MenuPauseState Time.timeScale == 0f.");

            // HitStop.Update() finishing a combat freeze while MenuPauseState.IsPaused must keep Time.timeScale == 0f
            HitStop hs = rig.HitStop;
            hs.Trigger(0.25f);
            BossDeathPlayerTestHarness.SetPrivateField(hs, "_resumeAt", Time.unscaledTime - 0.10f);
            BossDeathPlayerTestHarness.InvokePrivateMethod(hs, "Update");
            Assert.AreEqual(0f, Time.timeScale, 1e-5f, "Expired combat HitStop must NOT restore Time.timeScale while MenuPauseState.IsPaused.");

            MenuPauseState.Release();
            Time.timeScale = 1f;

            // B) Ambush trigger + audio fades frozen while MenuPauseState.IsPaused (with non-null HitStop)
            BossDeathPlayerTestHarness.SetPrivateField(rig.Encounter, "_hitStop", hs);
            FakeDefeatInfoBossPhase phase1 = CreateFakeDefeatInfoPhase("em02-p1", "Death", 1000);
            FakeDefeatInfoBossPhase phase2 = CreateFakeDefeatInfoPhase("em02-p2", "DEATH, STORM-CROWNED", 1750);
            var pendingSeqE = new AwaitableCompletionSource();
            rig.Encounter.PhaseTransitionSequence = (_, _, ct) =>
            {
                ct.Register(() => pendingSeqE.TrySetCanceled());
                return pendingSeqE.Awaitable;
            };
            rig.Encounter.SetPhases(new IBossPhase[] { phase1, phase2 });
            rig.Encounter.StartEncounter();
            phase1.RaisePhaseCompleted();
            Assert.AreEqual(BossEncounterState.FakeVictoryLure, rig.Encounter.State);

            // Seed active VO duck fade + place player inside ambush zone
            AudioSettingsService.SetVoDuckNormalized(0.95f);
            BossDeathPlayerTestHarness.SetPrivateField(rig.Encounter, "_voDuckNormalized", 0.95f);
            BossDeathPlayerTestHarness.SetPrivateField(rig.Encounter, "_voHoldRemaining", 0f);
            rig.Player.Controller.TeleportTo(new Vector2(12.1f, 0f), 1);

            MenuPauseState.Acquire();
            Time.timeScale = 0f;
            BossDeathPlayerTestHarness.InvokePrivateMethod(rig.Encounter, "Update");

            Assert.AreEqual(BossEncounterState.FakeVictoryLure, rig.Encounter.State,
                "Ambush trigger must NOT fire while MenuPauseState.IsPaused.");
            Assert.IsFalse(rig.Encounter.IsSequenceRunning);
            Assert.AreEqual(0.95f, AudioSettingsService.VoDuckNormalized, 1e-4f,
                "VO duck audio fades must freeze while MenuPauseState.IsPaused.");

            // Positive Control: Release MenuPauseState -> Update() resumes cleanly and fires Ambush
            MenuPauseState.Release();
            Time.timeScale = 1f;
            BossDeathPlayerTestHarness.InvokePrivateMethod(rig.Encounter, "Update");

            Assert.IsFalse(BossDeathPlayerTestHarness.GetPrivateField<bool>(rig.Encounter, "_wasMenuPaused"));
            Assert.AreEqual(BossEncounterState.Phase2Awakening, rig.Encounter.State,
                "Releasing MenuPauseState must allow Ambush trigger to fire cleanly.");
            Assert.IsTrue(rig.Encounter.IsSequenceRunning);
            pendingSeqE.TrySetCanceled();
        }

        [Test]
        public void Phase2Music_PreloadsAllThreeClipsAtFakeVictory_AndQuantizesOverdriveToDataDrivenBarSeconds()
        {
            EncounterRig rig = CreateEncounterRig(includeDeathBoss: false, maxBossHealth: 1000);
            BossDeathPhase2Data phase2Data = ScriptableObject.CreateInstance<BossDeathPhase2Data>();
            _created.Add(phase2Data);

            const string p2AudioRoot = "Assets/_Project/Features/BossDeath/Audio/Phase2";
            AudioClip introClip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{p2AudioRoot}/mus_boss2_eclipse_intro_01.ogg")
                ?? AudioClip.Create("p2_intro_mock", 141120, 2, 44100, false);
            AudioClip loopClip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{p2AudioRoot}/mus_boss2_eclipse_loop_01.ogg")
                ?? AudioClip.Create("p2_loop_mock", 3386880, 2, 44100, false);
            AudioClip overdriveClip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{p2AudioRoot}/mus_boss2_overdrive_stem_01.ogg")
                ?? AudioClip.Create("p2_over_mock", 3386880, 2, 44100, false);
            AudioClip sharedSfxClip = AudioClip.Create("em10_shared_clip", 4410, 1, 44100, false);
            _created.Add(sharedSfxClip);

            BossDeathPlayerTestHarness.SetPrivateField(phase2Data.Audio, "_eclipseIntroMusic", introClip);
            BossDeathPlayerTestHarness.SetPrivateField(phase2Data.Audio, "_eclipseLoopMusic", loopClip);
            BossDeathPlayerTestHarness.SetPrivateField(phase2Data.Audio, "_overdriveStemMusic", overdriveClip);

            Assert.AreEqual(141120, introClip.samples, "V5 intro must be exact 2 bars (141,120 samples).");
            Assert.AreEqual(1.60f, phase2Data.Audio.OverdriveQuantizeBarSeconds, 1e-4f);

            AudioSource introSrc = CreateObject("Em10Intro").AddComponent<AudioSource>();
            AudioSource loopSrc = CreateObject("Em10Loop").AddComponent<AudioSource>();
            AudioSource overSrc = CreateObject("Em10Overdrive").AddComponent<AudioSource>();
            overSrc.clip = overdriveClip;

            rig.Encounter.Configure(
                runSession: rig.RunSession,
                player: rig.Player.Controller,
                bounds: rig.Bounds,
                bossHealthBarHud: rig.BossHud,
                fadeOverlay: rig.FadeOverlay,
                flashOverlay: rig.FlashOverlay,
                cameraFollow: rig.CameraFollow,
                hitStop: rig.HitStop,
                leftArenaWall: rig.LeftWall,
                rightArenaWall: rig.RightWall,
                bossDoorWall: rig.BossDoorWall,
                bossDoorCollider: rig.BossDoorWall.WallCollider,
                exitTrigger: rig.ExitTrigger,
                data: rig.Data,
                playerInput: rig.Player.Input,
                musicIntroSource: introSrc,
                musicLoopSource: loopSrc,
                phaseHandoffMode: EncounterPhaseHandoffMode.FakeVictoryExitAmbush,
                musicOverdriveSource: overSrc,
                phase2Data: phase2Data);

            // 1. UnlockFakeVictoryDoor() preloads all 3 Phase 2 music clips cleanly
            rig.Encounter.UnlockFakeVictoryDoor();
            Assert.AreNotEqual(AudioDataLoadState.Failed, introClip.loadState);
            Assert.AreNotEqual(AudioDataLoadState.Failed, loopClip.loadState);
            Assert.AreNotEqual(AudioDataLoadState.Failed, overdriveClip.loadState);

            // 2. Overdrive bar quantization uses data-driven OverdriveQuantizeBarSeconds (not hardcoded 1.60s)
            BossDeathPlayerTestHarness.SetPrivateField(rig.Encounter, "_bossMusicPlaying", true);
            double nowDsp = AudioSettings.dspTime;

            // Default 1.60s bar: at elapsed 1.00s -> next bar offset = 0.60s
            BossDeathPlayerTestHarness.SetPrivateField(rig.Encounter, "_phase2LoopStartDsp", nowDsp - 1.00);
            rig.Encounter.TriggerPhase2OverdriveStem();
            double defaultOffset = rig.Encounter.Phase2OverdriveFadeStartDsp - nowDsp;
            Assert.AreEqual(0.60, defaultOffset, 0.08,
                $"Expected ~0.60s bar quantization for 1.60s bar at elapsed 1.00s, got {defaultOffset:F3}s.");

            // Custom 2.20s bar: at elapsed 1.50s -> next bar offset = 0.70s (hardcoded 1.60s would give 0.10s!)
            BossDeathPlayerTestHarness.SetPrivateField(phase2Data.Audio, "_overdriveQuantizeBarSeconds", 2.20f);
            nowDsp = AudioSettings.dspTime;
            BossDeathPlayerTestHarness.SetPrivateField(rig.Encounter, "_phase2LoopStartDsp", nowDsp - 1.50);
            rig.Encounter.TriggerPhase2OverdriveStem();
            double customOffset = rig.Encounter.Phase2OverdriveFadeStartDsp - nowDsp;
            Assert.AreEqual(0.70, customOffset, 0.08,
                $"Overdrive quantization must honor data-driven OverdriveQuantizeBarSeconds=2.20s (~0.70s), got {customOffset:F3}s.");

            // 3. CombatAudioHub Ambience vs SfxGameplay bus cooldown isolation
            GameObject hubGo = null;
            if (!CombatAudioHub.HasInstance)
            {
                hubGo = CreateObject("Em10CombatAudioHub");
                CombatAudioHub hub = hubGo.AddComponent<CombatAudioHub>();
                BossDeathPlayerTestHarness.InvokePrivateMethod(hub, "Awake");
            }

            try
            {
                CombatAudioHub.SetUnscaledClockOverrideForTests(500.0);
                Assert.IsTrue(
                    CombatAudioHub.PlayClip(sharedSfxClip, volume: 0.4f, priority: AudioPriority.Low, bus: AudioBus.Ambience),
                    "First Ambience clip play must succeed.");
                Assert.IsFalse(
                    CombatAudioHub.PlayClip(sharedSfxClip, volume: 0.4f, priority: AudioPriority.Low, bus: AudioBus.Ambience),
                    "Duplicate same-bus Ambience clip inside 40ms cooldown must be throttled.");
                Assert.IsTrue(
                    CombatAudioHub.PlayClip(sharedSfxClip, volume: 0.9f, priority: AudioPriority.Critical, bus: AudioBus.SfxGameplay),
                    "Same clip on SfxGameplay bus must NOT be swallowed by Ambience bus cooldown.");
            }
            finally
            {
                CombatAudioHub.SetUnscaledClockOverrideForTests(null);
                if (hubGo != null)
                {
                    UnityEngine.Object.DestroyImmediate(hubGo);
                }
            }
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

        private FakeDefeatInfoBossPhase CreateFakeDefeatInfoPhase(string phaseId, string displayName, int maxHealth)
        {
            GameObject go = CreateObject($"FakeDefeatInfoPhase_{phaseId}");
            Health health = go.AddComponent<Health>();
            health.Initialize(maxHealth, invulnerabilityAfterHit: 0f);
            return new FakeDefeatInfoBossPhase(phaseId, displayName, health);
        }

        private sealed class FakeDefeatInfoBossPhase : IBossPhase, IBossDefeatSequenceInfo
        {
            public string PhaseId { get; }
            public string DisplayName { get; }
            public Health Health { get; }
            public int PrepareForIntroCount { get; private set; }
            public int BeginCombatCount { get; private set; }
            public int DefeatSequenceCount { get; private set; }
            public int AbortCount { get; private set; }
            public bool PlayedWinJingle { get; set; }
            public bool WasSkipped { get; set; }

            public event Action<IBossPhase> PhaseCompleted;

            public FakeDefeatInfoBossPhase(string phaseId, string displayName, Health health)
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
