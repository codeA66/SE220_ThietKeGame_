using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Enemies;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.RunFlow;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeadCells.NhaGiamGiengChuong.Tests.Play
{
    public sealed class RunPlayTests : InputTestFixture
    {
        private Keyboard _keyboard;

        public override void Setup()
        {
            base.Setup();
            _keyboard = InputSystem.AddDevice<Keyboard>();
        }

        public override void TearDown()
        {
            Time.timeScale = 1f;
            RunSession.ClearContinuation();
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator WestImpactSword_PicksUpInRoomQ_AndSurvivesSwitchingSlots()
        {
            yield return PlayModeTestHelper.LoadLevelScene();
            var run = UnityEngine.Object.FindAnyObjectByType<LevelRunController>();
            yield return PlayModeTestHelper.WaitForPlaying(run);
            var player = run.Player;
            var pickup = UnityEngine.Object.FindObjectsByType<StarterWeaponPickup>().Single(candidate => candidate.IsImpactSword);
            Assert.AreEqual(MeleeVariant.Standard, player.Weapons.SwordVariant);
            Assert.IsTrue(player.Weapons.Equip(PlayerWeaponSlot.Bow));
            PlayModeTestHelper.PositionPlayerAtFeet(player, pickup.transform.position);
            var prompt = pickup.GetComponentInChildren<TextMesh>(true);
            yield return PlayModeTestHelper.WaitUntil(() => prompt.gameObject.activeInHierarchy, 3f, "The Room Q sword prompt did not open.");

            Press(_keyboard.eKey);
            yield return null;
            Release(_keyboard.eKey);
            yield return null;
            Assert.AreEqual(MeleeVariant.Impact, player.Weapons.SwordVariant);
            Assert.AreEqual(PlayerWeaponSlot.Sword, player.Weapons.Equipped);
            Assert.IsFalse(prompt.gameObject.activeInHierarchy);
            Assert.IsTrue(player.Weapons.Equip(PlayerWeaponSlot.Bow));
            Assert.IsTrue(player.Weapons.Equip(PlayerWeaponSlot.Sword));
            Assert.AreEqual(MeleeVariant.Impact, player.Weapons.SwordVariant);
        }

        [UnityTest]
        public IEnumerator UpperKBow_EquipsTheVariantWithoutRefillingAmmo()
        {
            yield return PlayModeTestHelper.LoadLevelScene();
            var run = UnityEngine.Object.FindAnyObjectByType<LevelRunController>();
            yield return PlayModeTestHelper.WaitForPlaying(run);
            var player = run.Player;
            var bow = player.GetComponent<PlayerBow>();
            var pickup = UnityEngine.Object.FindObjectsByType<StarterWeaponPickup>().Single(candidate => candidate.IsShortstringBow);
            var scanner = new MinimapWorldScanner(0.5f);
            var markers = new List<MinimapMarker>();
            scanner.CollectMarkers(player, markers, 1f);
            Assert.AreEqual(2, markers.Count(marker => marker.Kind == MinimapMarkerKind.Weapon));
            PlayModeTestHelper.PositionPlayerAtFeet(player, pickup.transform.position);
            var prompt = pickup.GetComponentInChildren<TextMesh>(true);
            yield return PlayModeTestHelper.WaitUntil(() => prompt.gameObject.activeInHierarchy, 3f, "The upper K bow prompt did not open.");
            Assert.AreEqual(RangedVariant.Standard, player.Weapons.BowVariant);
            Assert.IsTrue(bow.TryFire(player.transform.position, -1, false, bow.GetNextShot()));
            Assert.AreEqual(5, bow.Ammo);

            Press(_keyboard.eKey);
            yield return null;
            Release(_keyboard.eKey);
            yield return null;
            Assert.AreEqual(PlayerWeaponSlot.Bow, player.Weapons.Equipped);
            Assert.AreEqual(RangedVariant.Shortstring, player.Weapons.BowVariant);
            Assert.AreEqual(MeleeVariant.Standard, player.Weapons.SwordVariant);
            Assert.AreEqual(5, bow.Ammo);
            Assert.IsFalse(prompt.gameObject.activeInHierarchy);
            scanner.CollectMarkers(player, markers, 1f);
            Assert.AreEqual(1, markers.Count(marker => marker.Kind == MinimapMarkerKind.Weapon));
            Assert.IsTrue(markers.Any(marker => marker.Kind == MinimapMarkerKind.Weapon && marker.WorldPosition.x == -90f));

            Press(_keyboard.digit1Key);
            yield return null;
            Release(_keyboard.digit1Key);
            yield return null;
            Assert.AreEqual(PlayerWeaponSlot.Sword, player.Weapons.Equipped);
            Press(_keyboard.digit2Key);
            yield return null;
            Release(_keyboard.digit2Key);
            yield return null;
            Assert.AreEqual(PlayerWeaponSlot.Bow, player.Weapons.Equipped);
            Assert.AreEqual(RangedVariant.Shortstring, player.Weapons.BowVariant);
        }

        [UnityTest]
        public IEnumerator CisternCache_RequiresAllO1Enemies_AndPaysOnlyOnce()
        {
            yield return PlayModeTestHelper.LoadLevelScene();
            var run = UnityEngine.Object.FindAnyObjectByType<LevelRunController>();
            yield return PlayModeTestHelper.WaitForPlaying(run);
            var player = run.Player;
            var zone = UnityEngine.Object.FindObjectsByType<EncounterZone>().Single(candidate => candidate.HasClearReward);
            var cache = GameObject.Find("I27_CisternCache");
            var label = cache.GetComponentInChildren<Text>(true);
            var scanner = new MinimapWorldScanner(0.5f);
            scanner.ScanStaticLandmarks();
            var markers = new List<MinimapMarker>();
            Vector2 cacheMarker = (Vector2)cache.transform.position + Vector2.up * 0.6f;
            scanner.CollectMarkers(player, markers, 1f);
            Assert.IsTrue(markers.Any(marker => marker.Kind == MinimapMarkerKind.Chest
                && marker.WorldPosition == cacheMarker));
            Assert.IsTrue(markers.Any(marker => marker.Kind == MinimapMarkerKind.Chest && marker.WorldPosition.x == 72f));
            var sewerExit = UnityEngine.Object.FindObjectsByType<SecondaryBiomeExitTrigger>()
                .Single(candidate => candidate.name == "I15_SewerExitTrigger");
            PlayModeTestHelper.PositionPlayerAtFeet(player, cache.transform.position);
            yield return PlayModeTestHelper.WaitUntil(() => zone.IsActivated && label.gameObject.activeInHierarchy,
                3f, "The O1 cache prompt did not open.");
            Assert.AreEqual("Dọn khu chứa · 0/4", label.text);

            var strike = new DamageInfo(9999, 1, 0f, 0f, false, player.gameObject);
            foreach (var enemy in zone.Enemies.Take(3))
                Assert.IsTrue(enemy.GetComponent<Health>().TakeDamage(strike));
            yield return null;
            Assert.AreEqual("Dọn khu chứa · 3/4", label.text);
            Press(_keyboard.eKey);
            yield return null;
            Release(_keyboard.eKey);
            Assert.IsFalse(zone.IsClearRewardClaimed);

            Assert.IsTrue(zone.Enemies[3].GetComponent<Health>().TakeDamage(strike));
            var away = (Vector2)cache.transform.position + 3f * Vector2.right;
            PlayModeTestHelper.PositionPlayerAtFeet(player, away);
            yield return null;
            Press(_keyboard.eKey);
            yield return null;
            Release(_keyboard.eKey);
            Assert.IsFalse(zone.IsClearRewardClaimed);

            PlayModeTestHelper.PositionPlayerAtFeet(player, cache.transform.position);
            yield return PlayModeTestHelper.WaitUntil(() => label.gameObject.activeInHierarchy && label.text.Contains("25 vàng"),
                3f, "The cache did not unlock after the fourth O1 kill.");
            int goldBeforeClaim = Wallet.Gold;
            Press(_keyboard.eKey);
            yield return null;
            Release(_keyboard.eKey);
            Assert.IsTrue(zone.IsClearRewardClaimed);
            Assert.AreEqual(goldBeforeClaim + 25, Wallet.Gold);
            Assert.AreEqual("Đã nhận", label.text);
            scanner.CollectMarkers(player, markers, 1f);
            Assert.IsFalse(markers.Any(marker => marker.Kind == MinimapMarkerKind.Chest
                && marker.WorldPosition == cacheMarker));
            Assert.IsTrue(markers.Any(marker => marker.Kind == MinimapMarkerKind.Chest && marker.WorldPosition.x == 72f));
            Assert.IsFalse(sewerExit.FirstGuardian.IsDead);
            Assert.IsFalse(sewerExit.SecondGuardian.IsDead);

            yield return null;
            Press(_keyboard.eKey);
            yield return null;
            Release(_keyboard.eKey);
            Assert.AreEqual(goldBeforeClaim + 25, Wallet.Gold);
        }

        [UnityTest]
        public IEnumerator NorthGalleryUpgrade_CancelKeepsGoldAndConfirmationSpendsOnce()
        {
            yield return PlayModeTestHelper.LoadLevelScene();
            var run = UnityEngine.Object.FindAnyObjectByType<LevelRunController>();
            yield return PlayModeTestHelper.WaitForPlaying(run);
            var station = GameObject.Find("I25_Upgrade_RoomN").GetComponent<PowerScrollPickup>();
            var interaction = UnityEngine.Object.FindAnyObjectByType<PowerScrollInteraction>();
            var menu = UnityEngine.Object.FindAnyObjectByType<ScrollUpgradeMenu>();
            var hint = menu.GetComponentsInChildren<Text>(true).Single(t => t.name == "Instruction");
            var pause = UnityEngine.Object.FindAnyObjectByType<PauseMenuController>();
            var stats = run.Player.RunStats;
            Wallet.AddGold(50);

            Assert.IsTrue(interaction.Tick(station.transform.position, true, true, stats));
            Assert.IsTrue(hint.gameObject.activeInHierarchy);
            StringAssert.Contains("50 vàng", hint.text);
            Assert.AreEqual(50, Wallet.Gold);

            Press(_keyboard.escapeKey);
            yield return null;
            Release(_keyboard.escapeKey);
            yield return null;
            Assert.IsFalse(stats.IsChoosing);
            Assert.IsFalse(hint.gameObject.activeInHierarchy);
            Assert.IsFalse(pause.IsPaused);
            Assert.IsTrue(station.IsAvailable);
            Assert.AreEqual(50, Wallet.Gold);

            Assert.IsTrue(interaction.Tick(station.transform.position, true, true, stats));
            menu.ChooseBrutality();
            Assert.AreEqual(0, Wallet.Gold);
            Assert.AreEqual(2, stats.Level(CombatStat.Brutality));
            Assert.IsFalse(station.IsAvailable);
            Assert.IsFalse(hint.gameObject.activeInHierarchy);
        }

        [UnityTest]
        public IEnumerator P05_SameFrameExitAndLethalDamage_AlwaysSettlesLoss_AndArcherArrowCrossesRoomEOneWayPlatform()
        {
            // Part A: Same-frame I5 contact THEN lethal Health.TakeDamage -> Loss only
            yield return RunSameFrameConflictVariant(exitFirst: true);

            // Part B: Same-frame lethal Health.TakeDamage THEN I5 contact -> Loss only
            yield return RunSameFrameConflictVariant(exitFirst: false);

            // Part C: Explicit PlayMode proof that Archer arrow crosses Room E center OneWayPlatform [-4, 2] @ y=26 without despawning
            yield return PlayModeTestHelper.LoadLevelScene();
            var run = UnityEngine.Object.FindAnyObjectByType<LevelRunController>();
            var projSpawner = UnityEngine.Object.FindAnyObjectByType<ProjectileSpawner>();
            var archerE = UnityEngine.Object.FindObjectsByType<EnemyController>()
                .Single(e => e.name == "Enemy_Archer_E");
            yield return PlayModeTestHelper.WaitForPlaying(run);

            var arrowPrefab = archerE.Data.Skills.Select(s => s.ProjectilePrefab).FirstOrDefault(p => p != null);
            Assert.IsNotNull(arrowPrefab, "[P05/RoomEArrow] Missing Projectile_Arrow prefab on ArcherData.");
            var arrow = projSpawner.Get(arrowPrefab);
            // Fire directly across OneWay_E_Combat (x=[-4,2], y=[25.75,26.0]) at y=25.875 from x=4 leftward
            arrow.LaunchStraight(new Vector2(4f, 25.875f), new Vector2(-18f, 0f), damage: 15, knockback: 1f, owner: archerE.gameObject);

            bool crossedCenterPlatform = false;
            yield return PlayModeTestHelper.WaitUntil(() =>
            {
                if (arrow.IsLive && arrow.transform.position.x < -5f)
                    crossedCenterPlatform = true;
                return crossedCenterPlatform || !arrow.IsLive;
            }, 2.5f, "[P05/RoomEArrow] Timed out tracking arrow across Room E OneWayPlatform.");

            Assert.IsTrue(crossedCenterPlatform,
                $"[P05/RoomEArrow] Archer arrow must fly straight across Room E OneWayPlatform [-4,2]@26 without despawning. pos={arrow.transform.position}, live={arrow.IsLive}");
        }

        private IEnumerator RunSameFrameConflictVariant(bool exitFirst)
        {
            string label = exitFirst ? "ExitThenLethal" : "LethalThenExit";
            yield return PlayModeTestHelper.LoadLevelScene();

            var run = UnityEngine.Object.FindAnyObjectByType<LevelRunController>();
            var player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            var gate = UnityEngine.Object.FindAnyObjectByType<EncounterGate>();
            var exit = UnityEngine.Object.FindAnyObjectByType<ExitTrigger>();
            var panel = UnityEngine.Object.FindAnyObjectByType<ResultPanel>();
            yield return PlayModeTestHelper.WaitForPlaying(run);

            // Open gate I4 first
            var enemies = UnityEngine.Object.FindObjectsByType<EnemyController>();
            var zombieE = enemies.Single(e => e.name == "Enemy_Zombie_E");
            var archerE = enemies.Single(e => e.name == "Enemy_Archer_E");
            PlayModeTestHelper.PositionPlayerAtFeet(player, new Vector2(-13.5f, 24f));
            yield return new WaitForFixedUpdate();
            yield return null;
            Assert.IsTrue(zombieE.GetComponent<Health>().TakeDamage(new DamageInfo(9999, 1, 0f, 0f, false, player.gameObject)));
            Assert.IsTrue(archerE.GetComponent<Health>().TakeDamage(new DamageInfo(9999, 1, 0f, 0f, false, player.gameObject)));
            yield return null;
            Assert.IsTrue(gate.IsOpen, $"[P05/{label}] Gate I4 must be open.");

            var shownOutcomes = new List<LevelOutcome>();
            int winCandidates = 0;
            bool diedFired = false;
            int diedFrame = -1;
            panel.PanelShown += shownOutcomes.Add;
            exit.WinCandidateSubmitted += _ => winCandidates++;
            player.Health.Died += _ => { diedFired = true; diedFrame = Time.frameCount; };

            var playerCol = player.GetComponent<BoxCollider2D>();
            // Wait for start of a fresh frame then invoke both without yielding
            yield return null;
            int frameStart = Time.frameCount;
            int frameExit;
            int frameKill;

            if (exitFirst)
            {
                frameExit = Time.frameCount;
                bool submitted = exit.TrySubmitForCollider(playerCol, frameExit);
                Assert.IsTrue(submitted, $"[P05/{label}] Exit must register win candidate before lethal damage.");
                frameKill = Time.frameCount;
                Assert.IsTrue(player.Health.TakeDamage(new DamageInfo(9999, 1, 0f, 0f, false, null)));
            }
            else
            {
                frameKill = Time.frameCount;
                Assert.IsTrue(player.Health.TakeDamage(new DamageInfo(9999, 1, 0f, 0f, false, null)));
                frameExit = Time.frameCount;
                exit.TrySubmitForCollider(playerCol, frameExit);
            }

            Assert.AreEqual(frameStart, frameExit, $"[P05/{label}] Must execute in identical frame.");
            Assert.AreEqual(frameStart, frameKill, $"[P05/{label}] Must execute in identical frame.");
            Assert.IsTrue(diedFired, $"[P05/{label}] Real Health.Died must fire.");
            Assert.AreEqual(frameStart, diedFrame, $"[P05/{label}] Died frame must match.");
            if (exitFirst)
                Assert.AreEqual(1, winCandidates, $"[P05/{label}] ExitFirst must submit 1 win candidate before death.");

            // Wait for settlement on next frame(s)
            yield return PlayModeTestHelper.WaitUntil(() => run.IsEnded && panel.IsVisible, 5f, $"[P05/{label}] Run did not settle.");
            yield return null;

            Assert.AreEqual(LevelOutcome.Loss, run.Outcome, $"[P05/{label}] Loss must win same-frame tie.");
            Assert.IsFalse(run.CanContinue);
            Assert.AreEqual(1, shownOutcomes.Count, $"[P05/{label}] Panel must show exactly once.");
            Assert.AreEqual(LevelOutcome.Loss, shownOutcomes[0]);
            Assert.IsTrue(panel.IsVisible);
            Assert.AreEqual(ResultPanel.LossTitle, panel.TitleText.text);
        }

        [UnityTest]
        public IEnumerator P06_PostOutcomeLock_SurvivesHitStopAndRespawnDelay_WhileKeepingReplayUIActive()
        {
            yield return RunPostEndLockVariant(isWin: false);
            yield return RunPostEndLockVariant(isWin: true);
        }

        private IEnumerator RunPostEndLockVariant(bool isWin)
        {
            string label = isWin ? "AfterWin" : "AfterLoss";
            yield return PlayModeTestHelper.LoadLevelScene();

            var run = UnityEngine.Object.FindAnyObjectByType<LevelRunController>();
            var player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            var hitStop = UnityEngine.Object.FindAnyObjectByType<HitStop>();
            var gate = UnityEngine.Object.FindAnyObjectByType<EncounterGate>();
            var chest = UnityEngine.Object.FindAnyObjectByType<HealingChest>();
            var exit = UnityEngine.Object.FindAnyObjectByType<ExitTrigger>();
            var panel = UnityEngine.Object.FindAnyObjectByType<ResultPanel>();
            yield return PlayModeTestHelper.WaitForPlaying(run);

            if (isWin)
            {
                var enemies = UnityEngine.Object.FindObjectsByType<EnemyController>();
                PlayModeTestHelper.PositionPlayerAtFeet(player, new Vector2(-13.5f, 24f));
                yield return new WaitForFixedUpdate();
                yield return null;
                enemies.Single(e => e.name == "Enemy_Zombie_E").GetComponent<Health>().TakeDamage(new DamageInfo(9999, 1, 0f, 0f, false, player.gameObject));
                enemies.Single(e => e.name == "Enemy_Archer_E").GetComponent<Health>().TakeDamage(new DamageInfo(9999, 1, 0f, 0f, false, player.gameObject));
                yield return null;
                hitStop.Trigger(0.12f);
                Assert.AreEqual(0f, Time.timeScale, 0.0001f);
                exit.TrySubmitForCollider(player.GetComponent<BoxCollider2D>(), Time.frameCount);
            }
            else
            {
                hitStop.Trigger(0.12f);
                Assert.AreEqual(0f, Time.timeScale, 0.0001f);
                player.Health.TakeDamage(new DamageInfo(9999, 1, 0f, 0f, false, null));
            }

            yield return PlayModeTestHelper.WaitUntil(() => run.IsEnded && panel.IsVisible, 5f, $"[P06/{label}] Outcome did not settle.");

            // Wait for HitStop to finish and restore Time.timeScale == 1f
            yield return PlayModeTestHelper.WaitUntil(() => Time.timeScale >= 0.99f, 2f, $"[P06/{label}] HitStop did not resume timeScale.");

            int lockedHp = player.Health.Current;
            Vector3 lockedPos = player.transform.position;
            bool lockedChestReward = chest.HasReward;
            bool lockedGateOpen = gate.IsOpen;

            // Hold movement & interact while waiting > 1.6s normal gameplay time (past PlayerController's 1.5s auto-respawn delay)
            Press(_keyboard.dKey);
            Press(_keyboard.eKey);
            float startGameTime = Time.time;
            float deadline = Time.realtimeSinceStartup + 5f;
            while (Time.time - startGameTime < 1.65f)
            {
                if (Time.realtimeSinceStartup > deadline)
                    Assert.Fail($"[P06/{label}] Gameplay clock stalled.");
                yield return null;
            }
            Release(_keyboard.dKey);
            Release(_keyboard.eKey);

            // Attempt damage while locked -> must be vetoed
            Assert.IsFalse(player.Health.TakeDamage(new DamageInfo(25, 1, 0f, 0f, false, null)),
                $"[P06/{label}] Damage after end must be blocked.");

            Assert.IsTrue(panel.IsVisible, $"[P06/{label}] ResultPanel must remain visible.");
            Assert.AreEqual(1, panel.ShowCount, $"[P06/{label}] ResultPanel must only show once.");
            Assert.AreEqual(lockedHp, player.Health.Current, $"[P06/{label}] Player must NOT auto-respawn or change HP.");
            Assert.AreEqual(lockedPos, player.transform.position, $"[P06/{label}] Player must NOT move while locked.");
            Assert.AreEqual(lockedChestReward, chest.HasReward, $"[P06/{label}] Chest state preserved.");
            Assert.AreEqual(lockedGateOpen, gate.IsOpen, $"[P06/{label}] Gate state preserved.");
            Assert.IsTrue(panel.ReplayButton.interactable, $"[P06/{label}] Replay button remains interactive.");
        }

        [UnityTest]
        public IEnumerator P07_ReplayButton_ReloadsCleanRunAfterWinAndLoss_AndClearsOldProjectiles()
        {
            yield return RunReplayVariant(winFirstRun: true);
            yield return RunReplayVariant(winFirstRun: false);
        }

        [UnityTest]
        public IEnumerator I5Continuation_CarriesPlayerStateAndWallet_ThenRestartsAtTheFirstStage()
        {
            yield return PlayModeTestHelper.LoadLevelScene();
            var source = UnityEngine.Object.FindAnyObjectByType<LevelRunController>();
            var player = source.Player;
            var exit = UnityEngine.Object.FindAnyObjectByType<ExitTrigger>();
            var result = UnityEngine.Object.FindAnyObjectByType<ResultPanel>();
            yield return PlayModeTestHelper.WaitForPlaying(source);

            var scanner = new MinimapWorldScanner(0.5f);
            var markers = new List<MinimapMarker>();
            scanner.ScanStaticLandmarks();
            scanner.CollectMarkers(player, markers, 1f);
            Assert.AreEqual(3, markers.Count(marker => marker.Kind == MinimapMarkerKind.ExitLocked));
            var enemies = UnityEngine.Object.FindObjectsByType<EnemyController>();
            PlayModeTestHelper.PositionPlayerAtFeet(player, new Vector2(-13.5f, 24f));
            yield return new WaitForFixedUpdate();
            yield return null;
            Assert.IsTrue(enemies.Single(enemy => enemy.name == "Enemy_Zombie_E").GetComponent<Health>()
                .TakeDamage(new DamageInfo(9999, 1, 0f, 0f, false, player.gameObject)));
            Assert.IsTrue(enemies.Single(enemy => enemy.name == "Enemy_Archer_E").GetComponent<Health>()
                .TakeDamage(new DamageInfo(9999, 1, 0f, 0f, false, player.gameObject)));
            yield return null;
            Assert.IsTrue(exit.Gate.IsOpen);
            scanner.CollectMarkers(player, markers, 1f);
            Assert.AreEqual((Vector2)exit.transform.position,
                markers.Single(marker => marker.Kind == MinimapMarkerKind.Exit).WorldPosition);
            PlayModeTestHelper.PositionPlayerAtFeet(player, new Vector2(5f, 32.25f));

            player.RunStats.RestoreProgress(new PlayerRunStats.Progress(2, 1, 3, 58));
            player.Weapons.RestoreProgress(new PlayerWeaponLoadout.Progress(false, true, PlayerWeaponSlot.Bow,
                bowVariant: RangedVariant.Shortstring));
            Wallet.Reset();
            Wallet.AddGold(37);
            Wallet.AddGems(5);
            KillCounter.AddKill();
            int stageOneMaxHealth = player.Health.Max;

            Assert.IsTrue(exit.TryInteract());
            yield return PlayModeTestHelper.WaitUntil(() => result.IsVisible, 2f, "I5 result was not shown.");
            Assert.AreEqual(LevelOutcome.Win, source.Outcome);
            Assert.IsTrue(source.CanContinue);
            Assert.AreEqual(ResultPanel.StageCompleteTitle, result.TitleText.text);
            Assert.AreEqual(ResultPanel.ContinueLabel, result.ReplayButton.GetComponentInChildren<Text>(true).text);
            result.ReplayButton.onClick.Invoke();
            Assert.AreEqual(LevelPhase.Reloading, source.Phase);
            Assert.IsFalse(source.TryResultAction());

            RunSession stageTwo = null;
            yield return PlayModeTestHelper.WaitUntil(() =>
            {
                stageTwo = UnityEngine.Object.FindAnyObjectByType<RunSession>();
                return stageTwo != null && stageTwo.ContinuedFromFirstStage;
            }, 15f, "Main_Level did not restore the stage handoff.");
            Assert.AreEqual(RunSession.SecondStagePath, SceneManager.GetActiveScene().path);
            var continuedPlayer = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            var terminalExit = UnityEngine.Object.FindAnyObjectByType<LevelExitTrigger>();
            scanner.ScanStaticLandmarks();
            scanner.CollectMarkers(continuedPlayer, markers, 2f);
            Assert.AreEqual((Vector2)terminalExit.transform.position,
                markers.Single(marker => marker.Kind == MinimapMarkerKind.Exit).WorldPosition);
            Assert.AreEqual(58, continuedPlayer.Health.Current);
            Assert.AreEqual(stageOneMaxHealth, continuedPlayer.Health.Max);
            Assert.AreEqual(3, continuedPlayer.RunStats.Level(CombatStat.Brutality));
            Assert.AreEqual(2, continuedPlayer.RunStats.Level(CombatStat.Tactics));
            Assert.AreEqual(4, continuedPlayer.RunStats.Level(CombatStat.Survival));
            Assert.AreEqual(37, Wallet.Gold);
            Assert.AreEqual(5, Wallet.Gems);
            Assert.AreEqual(0, KillCounter.Kills);
            Assert.IsTrue(continuedPlayer.Weapons.Owns(PlayerWeaponSlot.Bow));
            Assert.IsFalse(continuedPlayer.Weapons.Owns(PlayerWeaponSlot.Sword));
            Assert.AreEqual(PlayerWeaponSlot.Bow, continuedPlayer.Weapons.Equipped);
            Assert.AreEqual(RangedVariant.Shortstring, continuedPlayer.Weapons.BowVariant);
            var pickups = UnityEngine.Object.FindObjectsByType<StarterWeaponPickup>(FindObjectsInactive.Include);
            Assert.IsFalse(pickups.Single(pickup => pickup.Slot == PlayerWeaponSlot.Bow).gameObject.activeSelf);
            Assert.IsTrue(pickups.Single(pickup => pickup.Slot == PlayerWeaponSlot.Sword).gameObject.activeSelf);

            Assert.IsTrue(stageTwo.CompleteRun());
            var terminalScreen = UnityEngine.Object.FindAnyObjectByType<DefeatScreen>();
            terminalScreen.GetComponentInChildren<Button>(true).onClick.Invoke();
            yield return PlayModeTestHelper.WaitUntil(() => SceneManager.GetActiveScene().path == RunSession.FirstStagePath,
                15f, "Retry did not return to the first stage.");
            var fresh = UnityEngine.Object.FindAnyObjectByType<LevelRunController>();
            yield return PlayModeTestHelper.WaitForPlaying(fresh);
            Assert.AreEqual(RangedVariant.Standard, fresh.Player.Weapons.BowVariant);
            Assert.AreEqual(fresh.Player.Health.Max, fresh.Player.Health.Current);
            Assert.AreEqual(1, fresh.Player.RunStats.Level(CombatStat.Brutality));
            Assert.AreEqual(1, fresh.Player.RunStats.Level(CombatStat.Tactics));
            Assert.AreEqual(1, fresh.Player.RunStats.Level(CombatStat.Survival));
            Assert.AreEqual(0, Wallet.Gold);
            Assert.AreEqual(0, Wallet.Gems);
        }

        private IEnumerator RunReplayVariant(bool winFirstRun)
        {
            string label = winFirstRun ? "AfterWin" : "AfterLoss";
            yield return PlayModeTestHelper.LoadLevelScene();

            var run1 = UnityEngine.Object.FindAnyObjectByType<LevelRunController>();
            var player1 = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            var gate1 = UnityEngine.Object.FindAnyObjectByType<EncounterGate>();
            var chest1 = UnityEngine.Object.FindAnyObjectByType<HealingChest>();
            var panel1 = UnityEngine.Object.FindAnyObjectByType<ResultPanel>();
            var spawner1 = UnityEngine.Object.FindAnyObjectByType<ProjectileSpawner>();
            yield return PlayModeTestHelper.WaitForPlaying(run1);

            // Mutate world state: wake E1, kill both E enemies (opens I4), damage Player & consume I3, launch an Archer arrow in flight
            var enemies1 = UnityEngine.Object.FindObjectsByType<EnemyController>();
            var zombieE1 = enemies1.Single(e => e.name == "Enemy_Zombie_E");
            var archerE1 = enemies1.Single(e => e.name == "Enemy_Archer_E");

            PlayModeTestHelper.PositionPlayerAtFeet(player1, new Vector2(-13.5f, 24f));
            yield return new WaitForFixedUpdate();
            yield return null;
            var arrowPrefab = archerE1.Data.Skills.Select(s => s.ProjectilePrefab).First(p => p != null);
            var oldArrow = spawner1.Get(arrowPrefab);
            var oldArrowEntityId = oldArrow.GetEntityId();
            oldArrow.LaunchStraight(new Vector2(5f, 26f), new Vector2(-5f, 0f), 10, 1f, archerE1.gameObject);

            zombieE1.GetComponent<Health>().TakeDamage(new DamageInfo(9999, 1, 0f, 0f, false, player1.gameObject));
            archerE1.GetComponent<Health>().TakeDamage(new DamageInfo(9999, 1, 0f, 0f, false, player1.gameObject));
            yield return null;
            Assert.IsTrue(gate1.IsOpen);

            PlayModeTestHelper.PositionPlayerAtFeet(player1, new Vector2(72f, 0f));
            yield return new WaitForFixedUpdate();
            player1.Health.TakeDamage(new DamageInfo(30, 1, 0f, 0f, false, null));
            Assert.IsTrue(player1.Flasks.TryStartDrink(false));
            Assert.IsTrue(player1.Flasks.TickDrink(PlayerFlaskInventory.DrinkDurationSeconds));
            Assert.IsTrue(chest1.TryInteract());
            Assert.IsTrue(chest1.IsConsumed);

            // Finish run 1
            if (winFirstRun)
                Assert.IsTrue(run1.RequestWin(Time.frameCount, "I18_PromenadeExitTrigger"));
            else
                player1.Health.TakeDamage(new DamageInfo(9999, 1, 0f, 0f, false, null));

            yield return PlayModeTestHelper.WaitUntil(() => run1.IsEnded && panel1.IsVisible, 5f, $"[P07/{label}] Run1 did not finish.");

            // Double-click ReplayButton -> only ONE reload triggers
            int replayCount = 0;
            run1.ReplayRequested += () => replayCount++;
            panel1.ReplayButton.onClick.Invoke();
            panel1.ReplayButton.onClick.Invoke();
            Assert.AreEqual(1, replayCount, $"[P07/{label}] Double-click must trigger exactly 1 reload.");

            // Wait until new LevelRunController instance replaces run1
            yield return PlayModeTestHelper.WaitUntil(() =>
            {
                var current = UnityEngine.Object.FindAnyObjectByType<LevelRunController>();
                return current != null && current != run1;
            }, 10f, $"[P07/{label}] Scene did not reload new LevelRunController.");

            var run2 = UnityEngine.Object.FindAnyObjectByType<LevelRunController>();
            var player2 = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            var gate2 = UnityEngine.Object.FindAnyObjectByType<EncounterGate>();
            var chest2 = UnityEngine.Object.FindAnyObjectByType<HealingChest>();
            var panel2 = UnityEngine.Object.FindAnyObjectByType<ResultPanel>();

            // Wait for fresh intro to complete
            yield return PlayModeTestHelper.WaitForPlaying(run2);

            // Verify clean reset of entire run
            Vector2 feet2 = PlayModeTestHelper.GetPlayerFeet(player2);
            Assert.AreEqual(3f, feet2.x, 0.25f, $"[P07/{label}/Reset] Player spawn X.");
            Assert.AreEqual(0f, feet2.y, 0.25f, $"[P07/{label}/Reset] Player spawn Y.");
            Assert.AreEqual(player2.Health.Max, player2.Health.Current, $"[P07/{label}/Reset] Full HP.");
            Assert.IsFalse(panel2.IsVisible, $"[P07/{label}/Reset] Panel hidden.");
            Assert.IsTrue(chest2.HasReward, $"[P07/{label}/Reset] I3 reward restored.");
            Assert.IsFalse(gate2.IsOpen, $"[P07/{label}/Reset] I4 closed.");
            Assert.IsTrue(gate2.GateBarrierRoot.activeInHierarchy, $"[P07/{label}/Reset] I4 barrier active.");

            var enemies2 = UnityEngine.Object.FindObjectsByType<EnemyController>(FindObjectsInactive.Include);
            Assert.AreEqual(34, enemies2.Length, $"[P07/{label}/Reset] All 34 enemies restored.");
            foreach (var e in enemies2)
            {
                Assert.IsFalse(e.enabled, $"[P07/{label}/Reset] {e.name} dormant.");
                Assert.AreEqual(e.Data.MaxHealth, e.GetComponent<Health>().Current, $"[P07/{label}/Reset] {e.name} full HP.");
            }

            var zones2 = UnityEngine.Object.FindObjectsByType<EncounterZone>();
            Assert.AreEqual(12, zones2.Length);
            Assert.IsTrue(zones2.All(z => !z.IsActivated), $"[P07/{label}/Reset] All 12 zones dormant.");

            // Old projectile from run 1 no longer exists
            Assert.IsTrue(oldArrow == null, $"[P07/{label}/Reset] Old projectile from previous run must be destroyed.");
            var liveProjectiles = UnityEngine.Object.FindObjectsByType<Projectile>();
            Assert.IsFalse(liveProjectiles.Any(p => p.GetEntityId() == oldArrowEntityId),
                $"[P07/{label}/Reset] Old projectile entity must not survive scene reload.");

            // Complete second run cleanly to verify no duplicate subscriptions
            int run2FinishedCount = 0;
            run2.Finished += _ => run2FinishedCount++;
            player2.Health.TakeDamage(new DamageInfo(9999, 1, 0f, 0f, false, null));
            yield return PlayModeTestHelper.WaitUntil(() => run2.IsEnded && panel2.IsVisible, 5f, $"[P07/{label}/Run2] Did not settle.");
            yield return null;
            Assert.AreEqual(1, run2FinishedCount, $"[P07/{label}/Run2] Finished must fire exactly once.");
            Assert.AreEqual(1, panel2.ShowCount, $"[P07/{label}/Run2] Panel must show exactly once.");
        }

        [UnityTest]
        public IEnumerator PauseMenu_StageRetry_RealSceneReload_PreservesCarriedProgress_WhileFullRestartResets()
        {
            RunSession.ClearContinuation();
            Wallet.Reset();
            Wallet.AddGold(275);
            Wallet.AddGems(9);

            // Stage a carried Stage 1 (Room S 3/3 Flasks + Shortstring Bow + scrolls) -> Stage 3 (DeathArena) handoff.
            var carriedEntryProgress = new PlayerController.RunProgress(
                new PlayerRunStats.Progress(brutality: 3, tactics: 2, survival: 1, currentHealth: 42),
                new PlayerWeaponLoadout.Progress(
                    hasSword: true,
                    hasBow: true,
                    equipped: PlayerWeaponSlot.Bow,
                    swordVariant: MeleeVariant.Impact,
                    bowVariant: RangedVariant.Shortstring),
                new PlayerFlaskInventory.Progress(currentFlasks: 1, maxFlasks: PlayerFlaskInventory.UpgradedMaxFlasks));

            Assert.IsTrue(RunSession.TryAdvanceStage(
                RunSession.SecondStagePath,
                RunSession.FirstStagePath,
                carriedEntryProgress,
                "EnterDeathArena"));

            int deathArenaIndex = SceneUtility.GetBuildIndexByScenePath(RunSession.ThirdStagePath);
            Assert.GreaterOrEqual(deathArenaIndex, 0, "DeathArena must be registered in EditorBuildSettings.");
            AsyncOperation loadOp = SceneManager.LoadSceneAsync(deathArenaIndex, LoadSceneMode.Single);
            Assert.IsNotNull(loadOp);
            yield return loadOp;

            RunSession stage3Run = null;
            PauseMenuController pauseMenu = null;
            PlayerController player = null;
            yield return PlayModeTestHelper.WaitUntil(() =>
            {
                stage3Run = UnityEngine.Object.FindAnyObjectByType<RunSession>();
                pauseMenu = UnityEngine.Object.FindAnyObjectByType<PauseMenuController>(FindObjectsInactive.Include);
                player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
                return stage3Run != null && pauseMenu != null && player != null && pauseMenu.CanPause;
            }, 15f, "DeathArena did not finish arrival and spawn PauseMenuController.");

            int stageEntryMaxHealth = player.Health.Max;
            Assert.AreEqual(RunSession.ThirdStagePath, SceneManager.GetActiveScene().path);
            Assert.AreEqual(42, player.Health.Current);
            Assert.AreEqual(1, player.Flasks.CurrentFlasks);
            Assert.AreEqual(PlayerFlaskInventory.UpgradedMaxFlasks, player.Flasks.MaxFlasks);
            Assert.AreEqual(275, Wallet.Gold);
            Assert.AreEqual(9, Wallet.Gems);

            // Mutate mid-stage HP, flask count, and gold before triggering "Chơi lại màn này" via real SceneManager.LoadSceneAsync.
            Assert.IsTrue(player.Health.TakeDamage(new DamageInfo(15, -1, 0f, 0f, false, null, false, false, true, true)));
            Assert.IsTrue(player.Flasks.TryStartDrink(isControlBlocked: false));
            Assert.IsTrue(player.Flasks.TickDrink(PlayerFlaskInventory.DrinkDurationSeconds));
            Assert.AreEqual(0, player.Flasks.CurrentFlasks);
            Assert.IsTrue(Wallet.TrySpendGold(100));

            var playerInput = player.GetComponent<PlayerInputReader>();
            Assert.IsTrue(pauseMenu.OpenPause());
            Assert.AreEqual(0f, Time.timeScale, 0.0001f);
            Assert.IsFalse(playerInput.enabled);

            Assert.IsTrue(pauseMenu.RestartRun());
            Assert.IsFalse(pauseMenu.IsPaused);
            Assert.IsFalse(playerInput.enabled, "PlayerInputReader must stay disabled during real async stage retry.");
            Assert.AreEqual(0f, Time.timeScale, 0.0001f, "Time.timeScale must stay frozen while dying scene unloads.");

            // Wait for the real reloaded DeathArena instance to finish Awake + Start.
            RunSession reloadedRun = null;
            PauseMenuController reloadedMenu = null;
            PlayerController reloadedPlayer = null;
            yield return PlayModeTestHelper.WaitUntil(() =>
            {
                reloadedRun = UnityEngine.Object.FindAnyObjectByType<RunSession>();
                reloadedMenu = UnityEngine.Object.FindAnyObjectByType<PauseMenuController>(FindObjectsInactive.Include);
                reloadedPlayer = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
                return reloadedRun != null && reloadedRun != stage3Run && reloadedMenu != null && reloadedPlayer != null && reloadedMenu.CanPause;
            }, 15f, "Real SceneManager.LoadSceneAsync stage retry did not reload DeathArena.");
            yield return null;

            var reloadedHitStop = UnityEngine.Object.FindAnyObjectByType<HitStop>();
            var reloadedInput = reloadedPlayer.GetComponent<PlayerInputReader>();
            Assert.AreEqual(RunSession.ThirdStagePath, SceneManager.GetActiveScene().path);
            Assert.AreEqual(1f, Time.timeScale, 0.0001f, "Reloaded scene must cleanly restore Time.timeScale == 1f.");
            Assert.IsFalse(reloadedHitStop != null && reloadedHitStop.IsMenuPaused, "Reloaded scene HitStop must not remain menu-paused.");
            Assert.IsTrue(reloadedInput.enabled, "Reloaded scene PlayerInputReader must be enabled.");
            Assert.AreEqual(stageEntryMaxHealth, reloadedPlayer.Health.Max);
            Assert.AreEqual(stageEntryMaxHealth, reloadedPlayer.Health.Current, "Stage retry must restore full HP.");
            Assert.AreEqual(PlayerFlaskInventory.UpgradedMaxFlasks, reloadedPlayer.Flasks.MaxFlasks,
                "Stage retry must preserve Room S 3/3 Flask upgrade across real reload.");
            Assert.AreEqual(PlayerFlaskInventory.UpgradedMaxFlasks, reloadedPlayer.Flasks.CurrentFlasks,
                "Stage retry must refill Flasks to full 3/3 across real reload.");
            Assert.AreEqual(4, reloadedPlayer.RunStats.Level(CombatStat.Brutality));
            Assert.AreEqual(3, reloadedPlayer.RunStats.Level(CombatStat.Tactics));
            Assert.AreEqual(2, reloadedPlayer.RunStats.Level(CombatStat.Survival));
            Assert.AreEqual(MeleeVariant.Impact, reloadedPlayer.Weapons.SwordVariant);
            Assert.AreEqual(RangedVariant.Shortstring, reloadedPlayer.Weapons.BowVariant);
            Assert.AreEqual(PlayerWeaponSlot.Bow, reloadedPlayer.Weapons.Equipped);
            Assert.AreEqual(275, Wallet.Gold, "Stage retry must restore exact stage-entry Gold across real reload.");
            Assert.AreEqual(9, Wallet.Gems, "Stage retry must restore exact stage-entry Gems across real reload.");
            Assert.AreEqual(RunSession.FirstStagePath, reloadedRun.RunOriginScenePath);
            Assert.IsTrue(reloadedRun.ContinuedFromFirstStage);
            Assert.IsNull(reloadedRun.IncomingArrivalCinematicId, "Stage retry must skip the arrival drop-in cinematic.");
            Assert.IsTrue(reloadedRun.HasStageEntryContinuation);

            // "Chơi lại từ đầu" (RestartFullRun) via real SceneManager.LoadSceneAsync must return to Stage 1 cleanly reset.
            Assert.IsTrue(reloadedMenu.OpenPause());
            Assert.IsTrue(reloadedMenu.RestartFullRun());
            yield return PlayModeTestHelper.WaitUntil(() => SceneManager.GetActiveScene().path == RunSession.FirstStagePath,
                15f, "RestartFullRun did not reload Stage 1 (NhaGiamGiengChuong).");

            var fresh = UnityEngine.Object.FindAnyObjectByType<LevelRunController>();
            Assert.IsNotNull(fresh);
            yield return PlayModeTestHelper.WaitForPlaying(fresh);
            Assert.AreEqual(1f, Time.timeScale, 0.0001f);
            Assert.AreEqual(PlayerFlaskInventory.DefaultStartingFlasks, fresh.Player.Flasks.MaxFlasks);
            Assert.AreEqual(PlayerFlaskInventory.DefaultStartingFlasks, fresh.Player.Flasks.CurrentFlasks);
            Assert.AreEqual(1, fresh.Player.RunStats.Level(CombatStat.Brutality));
            Assert.AreEqual(1, fresh.Player.RunStats.Level(CombatStat.Tactics));
            Assert.AreEqual(1, fresh.Player.RunStats.Level(CombatStat.Survival));
            Assert.AreEqual(0, Wallet.Gold);
            Assert.AreEqual(0, Wallet.Gems);
        }
    }
}
