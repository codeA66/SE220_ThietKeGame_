using System;
using System.Collections.Generic;
using System.IO;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.Player.StateMachine;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeadCells.NhaGiamGiengChuong.Tests.Unit
{
    /// <summary>
    /// Wave 3 EditMode verification for interconnected TeleportGate ring routing, SanctuaryShrine
    /// Gem/Gold sacrifice sink &amp; negative guards, and Stage 1 / Stage 2 Reliquary Shrine scene wiring.
    /// </summary>
    public sealed class Wave3Stage1AndShrineTests
    {
        private const string Stage1ScenePath = "Assets/_Project/Scenes/NhaGiamGiengChuong.unity";
        private const string Stage2ScenePath = "Assets/_Project/Scenes/Main_Level.unity";

        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();
        private string _savedScenePath;
        private bool _openedScene;

        private sealed class DummyPlayState : IPlayerState
        {
            public void Enter() { }
            public void Exit() { }
            public void Tick() { }
            public void FixedTick() { }
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                    UnityEngine.Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();

            if (_openedScene)
            {
                RestoreSavedScene(_savedScenePath);
                _openedScene = false;
                _savedScenePath = null;
            }

            MenuPauseState.ResetOnSingleSceneLoad();
            Wallet.Reset();
            AudioSettingsService.ResetStaticState();
            AudioSettingsService.ResetDefaults(savePrefs: false);
            Time.timeScale = 1f;
        }

        // ==================== 1. Interconnected TeleportGate Network ====================

        [Test]
        public void TeleportGate_ThreeDiscoveredGates_FormsDeterministicRing_WarpsFeetAndEnforcesSharedCooldown()
        {
            var playerGo = Track(new GameObject("Player"));
            playerGo.transform.position = new Vector3(10f, 0f, 0f);
            var rb = playerGo.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.gravityScale = 0f;
            var playerCol = playerGo.AddComponent<BoxCollider2D>();
            playerCol.size = new Vector2(0.8f, 1.6f);
            playerCol.offset = new Vector2(0f, 0.8f);
            var health = playerGo.AddComponent<Health>();
            health.Initialize(100, 0f);

            var run = Track(new GameObject("Run")).AddComponent<LevelRunController>();
            run.Configure(null, health);
            run.TickIntro(new DummyPlayState(), 0f);

            TeleportGate tp0 = CreateGate("TP_0", new Vector3(10f, 0f, 0f), run, health, playerCol, paired: null, startsDiscovered: true);
            TeleportGate tp1 = CreateGate("TP_1", new Vector3(60f, 4f, 0f), run, health, playerCol, paired: null, startsDiscovered: true);
            TeleportGate tp2 = CreateGate("TP_2", new Vector3(120f, 8f, 0f), run, health, playerCol, paired: null, startsDiscovered: true);

            // Deterministic ordering and ring resolution: TP_0 -> TP_1 -> TP_2 -> TP_0.
            var discovered = new List<TeleportGate>();
            int count = tp0.GetDiscoveredNetworkGates(discovered);
            Assert.AreEqual(3, count);
            Assert.AreSame(tp0, discovered[0]);
            Assert.AreSame(tp1, discovered[1]);
            Assert.AreSame(tp2, discovered[2]);

            Assert.AreSame(tp1, tp0.ResolveDestinationGate(), "TP_0 must route to TP_1 in 3-gate ring.");
            Assert.AreSame(tp2, tp1.ResolveDestinationGate(), "TP_1 must route to TP_2 in 3-gate ring.");
            Assert.AreSame(tp0, tp2.ResolveDestinationGate(), "TP_2 must wrap around to TP_0 in 3-gate ring.");

            TeleportGate lastOrigin = null;
            TeleportGate lastDest = null;
            tp0.Teleported += (origin, dest) =>
            {
                lastOrigin = origin;
                lastDest = dest;
            };

            Physics2D.SyncTransforms();

            // Warp TP_0 -> TP_1.
            Assert.IsTrue(tp0.TryTeleport(10.0f));
            Assert.AreSame(tp0, lastOrigin);
            Assert.AreSame(tp1, lastDest);
            Vector2 feetAt1 = EncounterZone.GetColliderFeet(playerCol);
            Assert.AreEqual(60f, feetAt1.x, 1e-3f);
            Assert.AreEqual(4f, feetAt1.y, 1e-3f);

            // Shared 0.25s cooldown blocks immediate bounce/hop at TP_1.
            Assert.IsFalse(tp1.TryTeleport(10.10f), "Shared 0.25s cooldown must block immediate teleport from destination gate.");
            Assert.AreEqual(60f, EncounterZone.GetColliderFeet(playerCol).x, 1e-3f);

            // After cooldown -> TP_1 warps to TP_2.
            Assert.IsTrue(tp1.TryTeleport(10.30f));
            Vector2 feetAt2 = EncounterZone.GetColliderFeet(playerCol);
            Assert.AreEqual(120f, feetAt2.x, 1e-3f);
            Assert.AreEqual(8f, feetAt2.y, 1e-3f);

            // After cooldown -> TP_2 warps back to TP_0.
            Assert.IsTrue(tp2.TryTeleport(10.60f));
            Vector2 feetBackAt0 = EncounterZone.GetColliderFeet(playerCol);
            Assert.AreEqual(10f, feetBackAt0.x, 1e-3f);
            Assert.AreEqual(0f, feetBackAt0.y, 1e-3f);
        }

        [Test]
        public void TeleportGate_TwoPairedGatesWithUndiscoveredTarget_RejectsTeleport_U18Parity()
        {
            var playerGo = Track(new GameObject("Player"));
            playerGo.transform.position = new Vector3(15f, 0f, 0f);
            var rb = playerGo.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.gravityScale = 0f;
            var playerCol = playerGo.AddComponent<BoxCollider2D>();
            playerCol.size = new Vector2(0.8f, 1.6f);
            playerCol.offset = new Vector2(0f, 0.8f);
            var health = playerGo.AddComponent<Health>();
            health.Initialize(100, 0f);

            var run = Track(new GameObject("Run")).AddComponent<LevelRunController>();
            run.Configure(null, health);
            run.TickIntro(new DummyPlayState(), 0f);

            TeleportGate gateA = CreateGate("TP_0", new Vector3(15f, 0f, 0f), run, health, playerCol, paired: null, startsDiscovered: true);
            TeleportGate gateB = CreateGate("TP_1", new Vector3(160f, 0f, 0f), run, health, playerCol, paired: gateA, startsDiscovered: false);
            gateA.Configure("TP_0", run, null, gateA.TriggerZone, gateB, true, Vector2.zero, playerHealth: health, playerCollider: playerCol);

            Physics2D.SyncTransforms();
            gateA.RefreshVisualState();

            Assert.IsTrue(gateA.IsDiscovered);
            Assert.IsFalse(gateB.IsDiscovered);
            Assert.IsNull(gateA.ResolveDestinationGate());
            Assert.IsFalse(gateA.CanTeleport, "Paired gate with undiscovered partner must have CanTeleport == false (U18 parity).");
            Assert.IsFalse(gateA.TryTeleport(10.0f));
            Assert.AreEqual(15f, EncounterZone.GetColliderFeet(playerCol).x, 1e-3f);
        }

        // ==================== 2. SanctuaryShrine Gold & Gem Sink ====================

        [Test]
        public void SanctuaryShrine_PrefersGemsThenFallsBackToGold_BoostsMaxHpHealsRefillsFlask_AndDepletesAfterMaxUses()
        {
            var playerGo = Track(new GameObject("Player"));
            playerGo.transform.position = new Vector3(5f, 0f, 0f);
            var playerCol = playerGo.AddComponent<BoxCollider2D>();
            playerCol.size = new Vector2(0.8f, 1.6f);
            playerCol.offset = new Vector2(0f, 0.8f);
            var health = playerGo.AddComponent<Health>();
            health.Initialize(100, 0f);
            Assert.IsTrue(health.TakeDamage(new DamageInfo(50, -1, 0f, 0f, false, null)));
            Assert.AreEqual(50, health.Current);

            var flasks = new PlayerFlaskInventory(health);
            Assert.IsTrue(flasks.TryStartDrink(isControlBlocked: false));
            Assert.IsTrue(flasks.TickDrink(PlayerFlaskInventory.DrinkDurationSeconds));
            int flasksAfterDrink = flasks.CurrentFlasks;
            Assert.Less(flasksAfterDrink, flasks.MaxFlasks);

            // Re-damage after flask drink so heal gain is unambiguous.
            health.RestoreLivingHealth(100, 40);

            var shrineGo = Track(new GameObject("ReliquaryShrine"));
            shrineGo.transform.position = new Vector3(5f, 0f, 0f);
            var trigger = shrineGo.AddComponent<BoxCollider2D>();
            trigger.isTrigger = true;
            trigger.size = new Vector2(2.6f, 2.2f);
            trigger.offset = new Vector2(0f, 1.1f);
            var sr = shrineGo.AddComponent<SpriteRenderer>();
            var promptGo = Track(new GameObject("Prompt"));
            promptGo.transform.SetParent(shrineGo.transform, false);
            promptGo.AddComponent<Text>();

            var shrine = shrineGo.AddComponent<SanctuaryShrine>();
            shrine.Configure(
                "TestReliquary",
                player: null,
                triggerZone: trigger,
                gemCost: 3,
                goldCost: 45,
                maxUses: 2,
                healFraction: 0.35f,
                maxHpBonusFraction: 0.12f,
                grantFlaskCharge: true,
                playerHealth: health,
                playerCollider: playerCol,
                promptIndicator: promptGo,
                shrineRenderer: sr,
                playerFlasks: flasks);

            var activations = new List<bool>();
            shrine.Activated += (s, paidWithGems) =>
            {
                Assert.AreSame(shrine, s);
                activations.Add(paidWithGems);
            };

            var captions = new List<AudioCaptionEvent>();
            Action<AudioCaptionEvent> onCaption = evt => captions.Add(evt);
            AudioSettingsService.OnAudioCaptionEvent += onCaption;
            try
            {
                Physics2D.SyncTransforms();
                Wallet.Reset();
                Wallet.AddGems(3);
                Wallet.AddGold(60);

                IMinimapMarkerSource markerSource = shrine;
                Assert.IsTrue(markerSource.TryGetMarker(out MinimapMarker markerBefore),
                    "Active SanctuaryShrine must expose a minimap marker.");
                Assert.AreEqual(MinimapMarkerKind.Chest, markerBefore.Kind);

                // Use #1: Prefers Gems (3) over Gold (45).
                Assert.IsTrue(shrine.TryInteract());
                Assert.AreEqual(0, Wallet.Gems, "Use #1 must spend 3 Gems first.");
                Assert.AreEqual(60, Wallet.Gold, "Gold must stay untouched when Gems pay for Use #1.");
                Assert.AreEqual(112, health.Max, "Max HP must increase by +12% (100 -> 112).");
                Assert.Greater(health.Current, 45, "Shrine must heal 35% of boosted Max HP.");
                Assert.AreEqual(flasksAfterDrink + 1, flasks.CurrentFlasks, "Shrine must refill +1 flask charge.");
                Assert.AreEqual(1, shrine.UsesCompleted);
                Assert.AreEqual(1, shrine.RemainingUses);
                Assert.IsFalse(shrine.IsDepleted);
                Assert.AreEqual(1, activations.Count);
                Assert.IsTrue(activations[0], "Activated event must report paidWithGems == true.");
                Assert.AreEqual(SanctuaryShrine.GemSacrificeCaption, captions[0].DisplayText);

                // Prepare for Use #2: drain 1 flask & lower HP; Gems == 0 (< 3), Gold == 60 (>= 45).
                Assert.IsTrue(flasks.TryStartDrink(isControlBlocked: false));
                Assert.IsTrue(flasks.TickDrink(PlayerFlaskInventory.DrinkDurationSeconds));
                health.RestoreLivingHealth(health.Max, 40);
                int maxBeforeUse2 = health.Max;

                // Use #2: Falls back to Gold (45) and depletes after _maxUses = 2.
                Assert.IsTrue(shrine.TryInteract());
                Assert.AreEqual(0, Wallet.Gems);
                Assert.AreEqual(15, Wallet.Gold, "Use #2 must fall back to Gold and spend 45 (60 -> 15).");
                Assert.Greater(health.Max, maxBeforeUse2);
                Assert.Greater(health.Current, 45);
                Assert.AreEqual(flasks.MaxFlasks, flasks.CurrentFlasks);
                Assert.AreEqual(2, shrine.UsesCompleted);
                Assert.AreEqual(0, shrine.RemainingUses);
                Assert.IsTrue(shrine.IsDepleted);
                Assert.IsFalse(shrine.PromptVisible);
                Assert.AreEqual(2, activations.Count);
                Assert.IsFalse(activations[1], "Activated event must report paidWithGems == false on Gold fallback.");
                Assert.AreEqual(SanctuaryShrine.GoldSacrificeCaption, captions[1].DisplayText);
                Assert.IsFalse(markerSource.TryGetMarker(out _),
                    "Depleted SanctuaryShrine must hide its minimap marker.");

                // Use #3: Depleted shrine rejects further interactions even if player has funds.
                Wallet.AddGems(10);
                Assert.IsFalse(shrine.TryInteract());
                Assert.AreEqual(10, Wallet.Gems);
            }
            finally
            {
                AudioSettingsService.OnAudioCaptionEvent -= onCaption;
            }
        }

        [Test]
        public void SanctuaryShrine_RejectsWhenInsufficientFunds_OutsideTrigger_Paused_OrDead()
        {
            var playerGo = Track(new GameObject("Player"));
            playerGo.transform.position = new Vector3(5f, 0f, 0f);
            var playerCol = playerGo.AddComponent<BoxCollider2D>();
            playerCol.size = new Vector2(0.8f, 1.6f);
            playerCol.offset = new Vector2(0f, 0.8f);
            var health = playerGo.AddComponent<Health>();
            health.Initialize(100, 0f);

            var shrineGo = Track(new GameObject("ReliquaryShrine_Neg"));
            shrineGo.transform.position = new Vector3(5f, 0f, 0f);
            var trigger = shrineGo.AddComponent<BoxCollider2D>();
            trigger.isTrigger = true;
            trigger.size = new Vector2(2.6f, 2.2f);
            trigger.offset = new Vector2(0f, 1.1f);

            var shrine = shrineGo.AddComponent<SanctuaryShrine>();
            shrine.Configure("NegShrine", null, trigger, gemCost: 3, goldCost: 45, maxUses: 2,
                playerHealth: health, playerCollider: playerCol);

            Physics2D.SyncTransforms();

            // 1. Insufficient funds (2 gems, 44 gold).
            Wallet.Reset();
            Wallet.AddGems(2);
            Wallet.AddGold(44);
            Assert.IsFalse(shrine.TryInteract(), "Shrine must reject when both Gems and Gold are below cost.");
            Assert.AreEqual(2, Wallet.Gems);
            Assert.AreEqual(44, Wallet.Gold);
            Assert.AreEqual(0, shrine.UsesCompleted);

            // 2. Outside trigger zone even with sufficient funds.
            Wallet.AddGems(5);
            playerGo.transform.position = new Vector3(40f, 0f, 0f);
            Physics2D.SyncTransforms();
            shrine.RefreshVisualState();
            Assert.IsFalse(shrine.PromptVisible);
            Assert.IsFalse(shrine.TryInteract(), "Shrine must reject when player is outside trigger zone.");
            Assert.AreEqual(7, Wallet.Gems);

            // Move back inside trigger zone.
            playerGo.transform.position = new Vector3(5f, 0f, 0f);
            Physics2D.SyncTransforms();

            // 3. Paused via MenuPauseState.
            MenuPauseState.Acquire();
            try
            {
                shrine.RefreshVisualState();
                Assert.IsFalse(shrine.PromptVisible);
                Assert.IsFalse(shrine.TryInteract(), "Shrine must reject while MenuPauseState.IsPaused.");
                Assert.AreEqual(7, Wallet.Gems);
            }
            finally
            {
                MenuPauseState.Release();
            }

            // 4. Dead player.
            Assert.IsTrue(health.TakeDamage(new DamageInfo(999, 1, 0f, 0f, false, null)));
            Assert.IsFalse(health.IsAlive);
            shrine.RefreshVisualState();
            Assert.IsFalse(shrine.PromptVisible);
            Assert.IsFalse(shrine.TryInteract(), "Shrine must reject when player is dead.");
            Assert.AreEqual(7, Wallet.Gems);
        }

        // ==================== 3. Scene Wiring Verification ====================

        [Test]
        public void SceneWiring_Stage1AndStage2ReliquaryShrines_PresentWithExpectedCostsAndRootHierarchy()
        {
            Assert.IsTrue(File.Exists(Stage1ScenePath), $"Missing Stage 1 scene '{Stage1ScenePath}'.");
            Assert.IsTrue(File.Exists(Stage2ScenePath), $"Missing Stage 2 scene '{Stage2ScenePath}'.");

            _savedScenePath = SceneManager.GetActiveScene().path;
            _openedScene = true;
            try
            {
                // Stage 1: NhaGiamGiengChuong.unity -> I28_ReliquaryShrine_Hub (_gemCost == 3, _goldCost == 45).
                Scene stage1 = EditorSceneManager.OpenScene(Stage1ScenePath, OpenSceneMode.Single);
                Transform hubTr = FindTransformInRoots(stage1.GetRootGameObjects(), "I28_ReliquaryShrine_Hub");
                Assert.IsNotNull(hubTr, "Stage 1 must contain I28_ReliquaryShrine_Hub.");

                var stage1Shrine = hubTr.GetComponent<SanctuaryShrine>();
                Assert.IsNotNull(stage1Shrine, "I28_ReliquaryShrine_Hub must carry SanctuaryShrine.");
                Assert.AreEqual(3, stage1Shrine.GemCost, "Stage 1 shrine _gemCost must be 3.");
                Assert.AreEqual(45, stage1Shrine.GoldCost, "Stage 1 shrine _goldCost must be 45.");
                Assert.AreEqual(2, stage1Shrine.MaxUses);
                Assert.IsNotNull(stage1Shrine.TriggerZone);
                Assert.IsTrue(stage1Shrine.TriggerZone.isTrigger);

                // Stage 2: Main_Level.unity -> Stage2_GothicReliquaryAltar at scene root, strictly outside Ossuary_Architecture_W4.
                Scene stage2 = EditorSceneManager.OpenScene(Stage2ScenePath, OpenSceneMode.Single);
                GameObject[] stage2Roots = stage2.GetRootGameObjects();
                Transform altarTr = FindTransformInRoots(stage2Roots, "Stage2_GothicReliquaryAltar");
                Transform ossuaryTr = FindTransformInRoots(stage2Roots, "Ossuary_Architecture_W4");
                Transform legacyCathedralTr = FindTransformInRoots(stage2Roots, "GothicDungeon_Cathedral_W2");

                Assert.IsNotNull(altarTr, "Stage 2 (Main_Level) must contain Stage2_GothicReliquaryAltar.");
                Assert.IsNotNull(ossuaryTr, "Stage 2 (Main_Level) must contain Ossuary_Architecture_W4.");
                Assert.IsNull(legacyCathedralTr, "Legacy GothicDungeon_Cathedral_W2 must be removed after Wave 4 Ossuary rebuild.");
                Assert.IsNull(altarTr.parent,
                    "Stage2_GothicReliquaryAltar must reside at the scene root (parent == null).");
                Assert.IsFalse(altarTr.IsChildOf(ossuaryTr),
                    "Stage2_GothicReliquaryAltar must be strictly outside Ossuary_Architecture_W4.");

                var stage2Shrine = altarTr.GetComponent<SanctuaryShrine>();
                Assert.IsNotNull(stage2Shrine, "Stage2_GothicReliquaryAltar must carry SanctuaryShrine.");
                Assert.AreEqual(3, stage2Shrine.GemCost, "Stage 2 altar _gemCost must be 3.");
                Assert.AreEqual(55, stage2Shrine.GoldCost, "Stage 2 altar _goldCost must be 55.");
                Assert.AreEqual(2, stage2Shrine.MaxUses);
                Assert.IsNotNull(stage2Shrine.TriggerZone);
                Assert.IsTrue(stage2Shrine.TriggerZone.isTrigger);
            }
            finally
            {
                RestoreSavedScene(_savedScenePath);
                _openedScene = false;
                _savedScenePath = null;
            }
        }

        // ==================== Helpers ====================

        private TeleportGate CreateGate(
            string gateId,
            Vector3 position,
            LevelRunController run,
            Health health,
            BoxCollider2D playerCol,
            TeleportGate paired,
            bool startsDiscovered)
        {
            var go = Track(new GameObject(gateId));
            go.transform.position = position;
            var trig = go.AddComponent<BoxCollider2D>();
            trig.isTrigger = true;
            trig.offset = new Vector2(0f, 1.0f);
            trig.size = new Vector2(2.5f, 2.0f);
            var gate = go.AddComponent<TeleportGate>();
            gate.Configure(
                gateId,
                run,
                null,
                trig,
                paired,
                startsDiscovered,
                Vector2.zero,
                playerHealth: health,
                playerCollider: playerCol);
            return gate;
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            _created.Add(obj);
            return obj;
        }

        private static Transform FindTransformInRoots(GameObject[] roots, string exactName)
        {
            if (roots == null)
                return null;
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] == null)
                    continue;
                Transform found = FindTransformRecursive(roots[i].transform, exactName);
                if (found != null)
                    return found;
            }
            return null;
        }

        private static Transform FindTransformRecursive(Transform current, string exactName)
        {
            if (current == null)
                return null;
            if (string.Equals(current.name, exactName, StringComparison.Ordinal))
                return current;
            for (int i = 0; i < current.childCount; i++)
            {
                Transform found = FindTransformRecursive(current.GetChild(i), exactName);
                if (found != null)
                    return found;
            }
            return null;
        }

        private static void RestoreSavedScene(string scenePath)
        {
            if (!string.IsNullOrEmpty(scenePath) && File.Exists(scenePath))
                EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            else
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }
}
