using System.Reflection;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.HUD;
using DeadCells.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace DeadCells.BossDeath.Tests
{
    public sealed class PlayerForcedMovementRecoveryTests
    {
        private GameObject _root;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("__PlayerForcedMovementRecoveryTests");
            MenuPauseState.ResetForDomainReload();
        }

        [TearDown]
        public void TearDown()
        {
            MenuPauseState.ResetForDomainReload();
            MinimapHud.SetSequenceBlocked(false);
            if (_root != null)
            {
                Object.DestroyImmediate(_root);
            }

            Time.timeScale = 1f;
        }

        [Test]
        public void BeginChokeLock_SetsKinematicZeroGravityBlocksNormalDamage_AndRestoresIdempotently()
        {
            BossDeathPlayerTestHarness h = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(1f, 2f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(h.Controller, "Start");

            Vector2 anchor = new Vector2(5.25f, 3.75f);
            h.Controller.BeginChokeLock(anchor, -1);

            Assert.IsTrue(h.Controller.IsInForcedLock);
            Assert.AreSame(h.Machine.Choke, h.Controller.CurrentState);
            Assert.AreEqual(RigidbodyType2D.Kinematic, h.Body.bodyType);
            Assert.AreEqual(0f, h.Body.gravityScale, 1e-5f);
            Assert.AreEqual(anchor, h.Body.position);
            Assert.AreEqual(-1, h.Context.FacingDirection);

            // Normal hits must be blocked during Choke (survival floor against stray sickles)
            Assert.IsFalse(h.Health.TakeDamage(new DamageInfo(25, 1, 2f, 0.2f, false, _root)));
            Assert.AreEqual(100, h.Health.Current);

            h.Controller.EndChokeLock();
            h.Controller.RestorePlayerControlAndPhysics();
            h.Controller.RestorePlayerControlAndPhysics();

            Assert.IsFalse(h.Controller.IsInForcedLock);
            Assert.AreEqual(RigidbodyType2D.Dynamic, h.Body.bodyType);
            Assert.AreEqual(h.Context.Config.GravityScale, h.Body.gravityScale, 1e-5f);
            Assert.AreEqual(h.DefaultExcludeLayers.value, h.Body.excludeLayers.value);
            Assert.IsTrue(h.Input.enabled);
        }

        [Test]
        public void BeginForcedDive_NoclipTrue_MovesDownwardWithoutStompEventsOrStreaks_AndRestoresCleanly()
        {
            BossDeathPlayerTestHarness.CreateGroundBox(
                _root.transform,
                "EastWingFloor",
                BossDeathPlayerTestHarness.GroundLayer,
                new Vector2(0f, 0f),
                new Vector2(20f, 1f));
            BossDeathPlayerTestHarness h = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(0f, 1.2f));
            Physics2D.SyncTransforms();

            bool stompStarted = false;
            bool stomped = false;
            bool stompEnded = false;
            h.Context.StompStarted += () => stompStarted = true;
            h.Context.Stomped += _ => stomped = true;
            h.Context.StompEnded += () => stompEnded = true;

            SimulationMode2D savedSimMode = Physics2D.simulationMode;
            try
            {
                Physics2D.simulationMode = SimulationMode2D.Script;
                float startY = h.Body.position.y;

                h.Controller.BeginForcedDive(20f, noclipGround: true);
                Assert.IsTrue(h.Controller.IsInForcedLock);
                Assert.AreSame(h.Machine.ForcedDive, h.Controller.CurrentState);
                Assert.AreEqual(RigidbodyType2D.Kinematic, h.Body.bodyType);
                Assert.AreEqual(0f, h.Body.gravityScale, 1e-5f);
                Assert.AreEqual(
                    h.GroundAndOneWayMask.value,
                    h.Body.excludeLayers.value & h.GroundAndOneWayMask.value,
                    "noclipGround: true must exclude ground layers on Rigidbody2D without touching scene colliders.");

                for (int i = 0; i < 8; i++)
                {
                    h.Machine.ForcedDive.FixedTick(0.02f);
                    Physics2D.Simulate(0.02f);
                }

                Assert.Less(h.Body.position.y, -0.5f, "Kinematic noclip dive must pass cleanly through East Wing floor.");
                Assert.Less(h.Body.position.y, startY - 2.5f);
                Assert.IsFalse(stompStarted, "ForcedDive must NOT emit StompStarted VFX streaks.");
                Assert.IsFalse(stomped, "ForcedDive must NOT trigger combat stomp damage/events.");

                h.Controller.EndForcedDive();
                Assert.IsFalse(stompEnded);
                Assert.IsFalse(h.Controller.IsInForcedLock);
                Assert.AreEqual(RigidbodyType2D.Dynamic, h.Body.bodyType);
                Assert.AreEqual(h.Context.Config.GravityScale, h.Body.gravityScale, 1e-5f);
                Assert.AreEqual(h.DefaultExcludeLayers.value, h.Body.excludeLayers.value);
            }
            finally
            {
                Physics2D.simulationMode = savedSimMode;
            }
        }

        [Test]
        public void BeginForcedDive_NoclipFalse_KeepsDynamicAndGroundCollision_DetectsLandingEvenWithoutInputPoll()
        {
            BossDeathPlayerTestHarness.CreateGroundBox(
                _root.transform,
                "DAEntranceFloor",
                BossDeathPlayerTestHarness.GroundLayer,
                new Vector2(0f, -0.5f),
                new Vector2(20f, 1f));
            BossDeathPlayerTestHarness h = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(0f, 2.0f));
            Physics2D.SyncTransforms();

            // Simulate _input disabled or uninitialized in EditMode to verify Update() still refreshes grounding & FSM
            h.Input.enabled = false;

            SimulationMode2D savedSimMode = Physics2D.simulationMode;
            try
            {
                Physics2D.simulationMode = SimulationMode2D.Script;
                h.Controller.BeginForcedDive(18f, noclipGround: false);

                Assert.IsTrue(h.Controller.IsInForcedLock);
                Assert.IsFalse(h.Controller.IsForcedDiveLanded);
                Assert.AreEqual(RigidbodyType2D.Dynamic, h.Body.bodyType);
                Assert.AreEqual(h.DefaultExcludeLayers.value, h.Body.excludeLayers.value);

                for (int i = 0; i < 20 && !h.Controller.IsForcedDiveLanded; i++)
                {
                    h.Machine.ForcedDive.FixedTick(0.02f);
                    Physics2D.Simulate(0.02f);
                    BossDeathPlayerTestHarness.InvokePrivateMethod(h.Controller, "Update");
                }

                Assert.IsTrue(h.Controller.IsForcedDiveLanded, "Dynamic arrival drop-in must detect floor landing even when Input is disabled.");
                Assert.AreEqual(0f, h.Body.linearVelocity.y, 0.05f);

                h.Controller.RestorePlayerControlAndPhysics();
                Assert.IsTrue(h.Input.enabled);
                Assert.IsFalse(h.Controller.IsInForcedLock);
            }
            finally
            {
                Physics2D.simulationMode = savedSimMode;
            }
        }

        [Test]
        public void PlayerDiedDuringForcedLock_RestoresPhysicsBeforeDeadState()
        {
            // Case A: Lethal Ultimate nuke during Choke
            BossDeathPlayerTestHarness h1 = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(0f, 2f));
            h1.Controller.BeginChokeLock(new Vector2(2f, 4f), 1);
            Assert.AreEqual(RigidbodyType2D.Kinematic, h1.Body.bodyType);

            bool killed1 = h1.Health.TakeDamage(new DamageInfo(
                amount: 999,
                direction: -1,
                knockback: 0f,
                stun: 0f,
                isCritical: false,
                source: _root,
                bypassDamageFilter: true,
                bypassInvulnerability: true));

            Assert.IsTrue(killed1);
            Assert.AreSame(h1.Machine.Dead, h1.Controller.CurrentState);
            Assert.IsFalse(h1.Controller.IsInForcedLock);
            Assert.AreEqual(RigidbodyType2D.Dynamic, h1.Body.bodyType);
            Assert.AreEqual(h1.Context.Config.GravityScale, h1.Body.gravityScale, 1e-5f);
            Assert.AreEqual(h1.DefaultExcludeLayers.value, h1.Body.excludeLayers.value);

            // Case B: Lethal bypass damage during ForcedDive noclip
            BossDeathPlayerTestHarness h2 = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(4f, 2f));
            h2.Controller.BeginForcedDive(20f, noclipGround: true);
            Assert.AreNotEqual(h2.DefaultExcludeLayers.value, h2.Body.excludeLayers.value);

            bool killed2 = h2.Health.TakeDamage(new DamageInfo(
                amount: 999,
                direction: 1,
                knockback: 0f,
                stun: 0f,
                isCritical: false,
                source: _root,
                bypassDamageFilter: true,
                bypassInvulnerability: true));

            Assert.IsTrue(killed2);
            Assert.AreSame(h2.Machine.Dead, h2.Controller.CurrentState);
            Assert.IsFalse(h2.Controller.IsInForcedLock);
            Assert.AreEqual(RigidbodyType2D.Dynamic, h2.Body.bodyType);
            Assert.AreEqual(h2.Context.Config.GravityScale, h2.Body.gravityScale, 1e-5f);
            Assert.AreEqual(h2.DefaultExcludeLayers.value, h2.Body.excludeLayers.value);
        }

        [Test]
        public void OnDisableAndOnDestroy_RestorePlayerControlAndPhysics()
        {
            BossDeathPlayerTestHarness h = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(0f, 3f));
            h.Controller.BeginForcedDive(20f, noclipGround: true);
            h.Controller.GrantBriefInvulnerability(0.5f);
            Assert.IsTrue(h.Controller.IsInForcedLock);
            Assert.IsTrue(h.Controller.IsPostCutsceneGraceActive);

            BossDeathPlayerTestHarness.InvokePrivateMethod(h.Controller, "OnDisable");
            Assert.IsFalse(h.Controller.IsInForcedLock);
            Assert.IsFalse(h.Controller.IsPostCutsceneGraceActive);
            Assert.AreEqual(RigidbodyType2D.Dynamic, h.Body.bodyType);
            Assert.AreEqual(h.Context.Config.GravityScale, h.Body.gravityScale, 1e-5f);
            Assert.AreEqual(h.DefaultExcludeLayers.value, h.Body.excludeLayers.value);

            // Re-lock and verify OnDestroy is also null-safe when Visual Animator is disabled/destroyed
            h.Controller.BeginChokeLock(new Vector2(1f, 3f), 1);
            h.Animator.enabled = false;
            Assert.DoesNotThrow(() => BossDeathPlayerTestHarness.InvokePrivateMethod(h.Controller, "OnDestroy"));
            Assert.AreEqual(RigidbodyType2D.Dynamic, h.Body.bodyType);
            Assert.AreEqual(h.DefaultExcludeLayers.value, h.Body.excludeLayers.value);
        }

        [Test]
        public void PlayerControllerStart_DoesNotClobberActiveForcedLock()
        {
            BossDeathPlayerTestHarness h = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(0f, 4f));
            h.Controller.BeginForcedDive(18f, noclipGround: false);
            Assert.AreSame(h.Machine.ForcedDive, h.Controller.CurrentState);

            BossDeathPlayerTestHarness.InvokePrivateMethod(h.Controller, "Start");
            Assert.AreSame(h.Machine.ForcedDive, h.Controller.CurrentState,
                "PlayerController.Start() must not overwrite an active ForcedDive or Choke state.");
        }

        [Test]
        public void ForcedLock_IgnoresStagger_ResetsCrouchColliderDroppedPlatformAndBowLayer_AndCountsDownUnscaledGrace()
        {
            GameObject oneWayGo = BossDeathPlayerTestHarness.CreateGroundBox(
                _root.transform,
                "OneWayDeck",
                BossDeathPlayerTestHarness.OneWayLayer,
                new Vector2(0f, 0f),
                new Vector2(6f, 0.25f));
            BoxCollider2D oneWayCol = oneWayGo.GetComponent<BoxCollider2D>();

            BossDeathPlayerTestHarness h = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(0f, 1f));
            Vector2 standingSize = h.Collider.size;
            int bowLayerIndex = h.Animator.GetLayerIndex("Bow");
            Assert.GreaterOrEqual(bowLayerIndex, 0);

            // Simulate active crouch, bow draw, and dropped platform ignore-collision prior to Choke
            h.Context.SetCrouchCollider(true);
            Assert.Less(h.Collider.size.y, standingSize.y - 0.05f);
            h.AnimatorBridge.DrawBow(crouching: true, normalizedTime: 0.5f);
            Assert.AreEqual(1f, h.Animator.GetLayerWeight(bowLayerIndex), 1e-5f);

            Physics2D.IgnoreCollision(h.Collider, oneWayCol, true);
            BossDeathPlayerTestHarness.SetPrivateField(h.Context, "_droppedPlatform", oneWayCol);

            // Enter Choke: immediately stands collider up, hides bow layer, and ignores Stagger
            h.Controller.BeginChokeLock(new Vector2(0f, 2f), 1);
            Assert.AreEqual(standingSize.y, h.Collider.size.y, 1e-5f);
            Assert.AreEqual(0f, h.Animator.GetLayerWeight(bowLayerIndex), 1e-5f);

            h.Controller.Stagger(0.5f, -1);
            Assert.AreSame(h.Machine.Choke, h.Controller.CurrentState, "Stagger must be ignored during forced lock.");

            // Restore clears _droppedPlatform IgnoreCollision cleanly
            h.Controller.RestorePlayerControlAndPhysics();
            Assert.IsFalse(Physics2D.GetIgnoreCollision(h.Collider, oneWayCol));
            Assert.IsFalse(h.Context.IsDroppingThrough);

            // EnterTransitionLock (ScriptedWalk) must ALSO be cleared by RestorePlayerControlAndPhysics on skip/abort
            h.Controller.EnterTransitionLock();
            Assert.IsTrue(h.Controller.IsInScriptedSequence);
            h.Controller.RestorePlayerControlAndPhysics();
            Assert.IsFalse(h.Controller.IsInScriptedSequence,
                "RestorePlayerControlAndPhysics must exit ScriptedWalk so skip/abort before dive never soft-locks the player.");
            Assert.IsFalse(h.Context.IsInvulnerable);

            // 0.6s Hold-to-Skip test seam on PlayerInputReader
            Assert.IsFalse(h.Input.IsSkipHeld);
            h.Input.SetSkipHeldForTests(true);
            Assert.IsTrue(h.Input.IsSkipHeld);
            h.Input.SetSkipHeldForTests(false);
            Assert.IsFalse(h.Input.IsSkipHeld);

            // Unscaled 0.5s post-cutscene grace blocks hits and stagger without depending on Time.time
            h.Controller.GrantBriefInvulnerability(0.5f);
            Assert.IsTrue(h.Controller.IsPostCutsceneGraceActive);
            Assert.IsFalse(h.Health.TakeDamage(new DamageInfo(20, -1, 0f, 0f, false, _root)));
            h.Controller.Stagger(0.4f, -1);
            Assert.AreNotSame(h.Machine.Hurt, h.Controller.CurrentState, "Stagger must be ignored during post-cutscene grace.");

            h.Controller.AdvancePostCutsceneGrace(0.25f);
            Assert.IsTrue(h.Controller.IsPostCutsceneGraceActive);

            h.Controller.AdvancePostCutsceneGrace(0.26f);
            Assert.IsFalse(h.Controller.IsPostCutsceneGraceActive);
            Assert.IsTrue(h.Health.TakeDamage(new DamageInfo(20, -1, 0f, 0f, false, _root)));
            Assert.AreEqual(80, h.Health.Current);
        }

        [Test]
        public void MinimapHud_BlocksAndReleasesFullMapPause_OnForcedLockHiddenHudOrSequenceBlocked()
        {
            MethodInfo resetHudStatics = typeof(DarkFantasyHud).GetMethod("ResetStatics", BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo resetMinimapStatics = typeof(MinimapHud).GetMethod("ResetStaticState", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(resetHudStatics);
            Assert.IsNotNull(resetMinimapStatics);
            resetHudStatics.Invoke(null, null);
            resetMinimapStatics.Invoke(null, null);

            BossDeathPlayerTestHarness h = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(0f, 1f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(h.Controller, "Start");

            var hitStopGo = new GameObject("MinimapTestHitStop");
            hitStopGo.transform.SetParent(_root.transform);
            HitStop hitStop = hitStopGo.AddComponent<HitStop>();

            // HealthBarView on a Canvas (without legacy PlayerHealthHud) to verify Canvas fallback
            var hudCanvasGo = new GameObject("PlayerHUDCanvas", typeof(RectTransform), typeof(Canvas));
            hudCanvasGo.transform.SetParent(_root.transform, false);
            var healthViewGo = new GameObject("HealthBar", typeof(RectTransform));
            healthViewGo.transform.SetParent(hudCanvasGo.transform, false);
            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(healthViewGo.transform, false);
            HealthBarView healthBarView = healthViewGo.AddComponent<HealthBarView>();
            BossDeathPlayerTestHarness.SetPrivateField(healthBarView, "_fill", fillGo.GetComponent<RectTransform>());

            var minimapGo = new GameObject("MinimapHudTest");
            minimapGo.transform.SetParent(_root.transform);
            MinimapHud minimap = minimapGo.AddComponent<MinimapHud>();
            BossDeathPlayerTestHarness.InvokePrivateMethod(minimap, "Start");

            try
            {
                // Baseline: Full map opens and acquires menu pause
                minimap.SetFullMapOpen(true);
                Assert.IsTrue(minimap.IsFullMapOpen);
                Assert.IsTrue(hitStop.IsMenuPaused);

                // 1) Sequence block (used during intro, ultimate, and defeat cinematics) closes map & releases pause
                MinimapHud.SetSequenceBlocked(true);
                Assert.IsTrue(MinimapHud.IsSequenceBlocked);
                BossDeathPlayerTestHarness.InvokePrivateMethod(minimap, "Update");
                Assert.IsFalse(minimap.IsFullMapOpen);
                Assert.IsFalse(hitStop.IsMenuPaused);
                minimap.ToggleFullMap();
                Assert.IsFalse(minimap.IsFullMapOpen, "ToggleFullMap must remain blocked while IsSequenceBlocked is true.");
                MinimapHud.SetSequenceBlocked(false);

                // 2) Forced lock (Choke / ForcedDive) blocks & closes full map
                minimap.SetFullMapOpen(true);
                Assert.IsTrue(minimap.IsFullMapOpen);
                h.Controller.BeginChokeLock(new Vector2(0f, 2f), 1);
                BossDeathPlayerTestHarness.InvokePrivateMethod(minimap, "Update");
                Assert.IsFalse(minimap.IsFullMapOpen);
                Assert.IsFalse(hitStop.IsMenuPaused);
                h.Controller.RestorePlayerControlAndPhysics();

                // 3) DarkFantasyHud.SetVisible(false) synchronously closes full map & releases HitStop menu pause immediately
                minimap.SetFullMapOpen(true);
                Assert.IsTrue(minimap.IsFullMapOpen);
                Assert.IsTrue(hitStop.IsMenuPaused);
                DarkFantasyHud.SetVisible(false);
                Assert.IsFalse(minimap.IsFullMapOpen,
                    "DarkFantasyHud.SetVisible(false) must synchronously close an open full map without waiting a frame.");
                Assert.IsFalse(hitStop.IsMenuPaused,
                    "DarkFantasyHud.SetVisible(false) must immediately release HitStop menu pause so Time.timeScale is not stuck at 0.");
                BossDeathPlayerTestHarness.InvokePrivateMethod(minimap, "Update");
                Assert.IsFalse(minimap.IsFullMapOpen);
                Assert.IsFalse(hitStop.IsMenuPaused);
                DarkFantasyHud.SetVisible(true);

                // 4) Disabling the resolved HealthBarView Canvas also blocks full map
                hudCanvasGo.GetComponent<Canvas>().enabled = false;
                minimap.ToggleFullMap();
                Assert.IsFalse(minimap.IsFullMapOpen);
            }
            finally
            {
                MinimapHud.SetSequenceBlocked(false);
                resetHudStatics.Invoke(null, null);
                resetMinimapStatics.Invoke(null, null);
            }
        }

        [Test]
        public void PlayerPostCutsceneGrace_AndCameraShakePunch_FreezeDuringMenuPause_AndCameraFocusUsesUnscaledTime()
        {
            BossDeathPlayerTestHarness.CreateGroundBox(
                _root.transform,
                "Em09Floor",
                BossDeathPlayerTestHarness.GroundLayer,
                new Vector2(0f, -0.5f),
                new Vector2(30f, 1f));
            BossDeathPlayerTestHarness h = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(0f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(h.Controller, "Start");
            Physics2D.SyncTransforms();

            // 1. 0.5s Post-Cutscene Grace freezes during MenuPauseState and resumes after Release
            h.Controller.GrantBriefInvulnerability(0.5f);
            Assert.IsTrue(h.Controller.IsPostCutsceneGraceActive);

            MenuPauseState.Acquire();
            h.Controller.AdvancePostCutsceneGrace(0.75f);
            Assert.IsTrue(h.Controller.IsPostCutsceneGraceActive,
                "0.5s post-cutscene grace must freeze while MenuPauseState.IsPaused.");

            MenuPauseState.Release();
            h.Controller.AdvancePostCutsceneGrace(0.45f);
            Assert.IsTrue(h.Controller.IsPostCutsceneGraceActive, "Grace must still be active at 0.45s unpaused.");
            h.Controller.AdvancePostCutsceneGrace(0.10f);
            Assert.IsFalse(h.Controller.IsPostCutsceneGraceActive, "Grace must expire cleanly after 0.50s unpaused.");

            // 2. CameraFollow2D Shake quadratic Trauma^2 & Punch tick during HitStop (deltaTime==0), freeze during MenuPauseState
            var camGo = new GameObject("Em09Camera", typeof(Camera), typeof(CameraFollow2D));
            camGo.transform.SetParent(_root.transform, false);
            Camera cam = camGo.GetComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 7.0f;
            CameraFollow2D camFollow = camGo.GetComponent<CameraFollow2D>();
            BossDeathPlayerTestHarness.SetPrivateField(camFollow, "_target", h.PlayerGo.transform);
            BossDeathPlayerTestHarness.InvokePrivateMethod(camFollow, "Awake");
            BossDeathPlayerTestHarness.InvokePrivateMethod(camFollow, "Start");

            camFollow.Shake(1.0f, 1.0f);
            camFollow.Punch(Vector2.right, 1.0f, 1.0f);
            Assert.AreEqual(1.0f, camFollow.CurrentShakeAmplitude, 1e-4f);
            Assert.AreEqual(1.0f, camFollow.CurrentPunchOffset.x, 1e-4f);

            // HitStop freeze (deltaTime == 0) still advances unscaledFxDt with quadratic Trauma^2 falloff (0.5^2 = 0.25)
            camFollow.StepCamera(deltaTime: 0f, unscaledFxDt: 0.5f, isMenuPaused: false);
            Assert.AreEqual(0.25f, camFollow.CurrentShakeAmplitude, 1e-4f,
                "CameraFollow2D.Shake must decay quadratically (Trauma^2) during HitStop deltaTime == 0.");
            Assert.AreEqual(0.25f, camFollow.CurrentPunchOffset.x, 1e-4f,
                "CameraFollow2D.Punch must decay quadratically during HitStop deltaTime == 0.");

            // Menu pause completely freezes both Shake & Punch (via StepCamera AND LateUpdate)
            MenuPauseState.Acquire();
            Vector3 pausedCamPos = camGo.transform.position;
            camFollow.StepCamera(deltaTime: 0.25f, unscaledFxDt: 0.5f, isMenuPaused: true);
            BossDeathPlayerTestHarness.InvokePrivateMethod(camFollow, "LateUpdate");
            Assert.AreEqual(0.25f, camFollow.CurrentShakeAmplitude, 1e-4f, "Shake must freeze while MenuPauseState.IsPaused.");
            Assert.AreEqual(0.25f, camFollow.CurrentPunchOffset.x, 1e-4f, "Punch must freeze while MenuPauseState.IsPaused.");
            Assert.AreEqual(pausedCamPos, camGo.transform.position, "Camera transform must freeze while MenuPauseState.IsPaused.");
            MenuPauseState.Release();

            camFollow.StepCamera(deltaTime: 0f, unscaledFxDt: 0.55f, isMenuPaused: false);
            Assert.AreEqual(0f, camFollow.CurrentShakeAmplitude, 1e-4f);
            Assert.AreEqual(0f, camFollow.CurrentPunchOffset.sqrMagnitude, 1e-4f);

            // 3. BeginFocusOverride advances smoothly under Time.timeScale == 0.25f (unscaled camera clock)
            Time.timeScale = 0.25f;
            float startCamX = camGo.transform.position.x;
            camFollow.BeginFocusOverride(new Vector2(10f, 5f), smoothTime: 0.20f, targetOrthoSize: 5.5f);
            for (int i = 0; i < 12; i++)
            {
                camFollow.StepCamera(deltaTime: 0.05f, unscaledFxDt: 0.05f, isMenuPaused: false);
            }
            Assert.Greater(camGo.transform.position.x, startCamX + 5.0f,
                "BeginFocusOverride must advance smoothly toward target under Time.timeScale == 0.25f.");
            Assert.Less(cam.orthographicSize, 6.2f,
                "BeginFocusOverride must damp orthographicSize smoothly under Time.timeScale == 0.25f.");
            camFollow.EndFocusOverride(0f);
            Time.timeScale = 1f;

            // 4. 2-arg NotifyBossBlinkHysteresis(0.22f, 1.8f) unlocks early on >= 1.8u displacement
            h.PlayerGo.transform.position = new Vector3(0f, 0f, 0f);
            camFollow.SnapToTarget();
            camFollow.NotifyBossBlinkHysteresis(0.22f, 1.8f);
            Assert.IsTrue(camFollow.IsBlinkHysteresisActive);

            h.PlayerGo.transform.position = new Vector3(0.5f, 0f, 0f);
            camFollow.StepCamera(deltaTime: 0.05f, unscaledFxDt: 0.05f, isMenuPaused: false);
            Assert.IsTrue(camFollow.IsBlinkHysteresisActive, "Small displacement (< 1.8u) must keep blink hysteresis active.");

            h.PlayerGo.transform.position = new Vector3(2.0f, 0f, 0f);
            camFollow.StepCamera(deltaTime: 0.01f, unscaledFxDt: 0.01f, isMenuPaused: false);
            Assert.IsFalse(camFollow.IsBlinkHysteresisActive,
                "Displacement >= 1.8u must unlock NotifyBossBlinkHysteresis(0.22f, 1.8f) early.");

            // 5. ApplyNonDamagingKnockback moves via velocity without TeleportTo and deals 0 damage
            SimulationMode2D savedSimMode = Physics2D.simulationMode;
            try
            {
                Physics2D.simulationMode = SimulationMode2D.Script;
                h.Controller.TeleportTo(new Vector2(0f, 0f), 1);
                Physics2D.SyncTransforms();
                h.Context.RefreshFrame();
                int hpBefore = h.Health.Current;
                float xBefore = h.Body.position.x;

                h.Controller.ApplyNonDamagingKnockback(directionX: 1f, distanceUnits: 3.0f, durationSeconds: 0.22f);

                Assert.AreEqual(xBefore, h.Body.position.x, 1e-4f,
                    "ApplyNonDamagingKnockback must NOT teleport the player synchronously.");
                Assert.Greater(h.Context.ExternalPushVelocityX, 20f,
                    "ApplyNonDamagingKnockback must impart initial horizontal push velocity v0 = 2*d/t (~27.27 u/s).");

                for (int i = 0; i < 12; i++)
                {
                    BossDeathPlayerTestHarness.InvokePrivateMethod(h.Controller, "FixedUpdate");
                    Physics2D.Simulate(0.02f);
                }

                Assert.Greater(h.Body.position.x, xBefore + 1.5f,
                    "ApplyNonDamagingKnockback must smoothly displace player via physics velocity.");
                Assert.AreEqual(hpBefore, h.Health.Current,
                    "ApplyNonDamagingKnockback must deal zero damage.");
            }
            finally
            {
                Physics2D.simulationMode = savedSimMode;
            }
        }
    }
}
