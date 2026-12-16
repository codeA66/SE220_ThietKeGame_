using System;
using System.Collections.Generic;
using System.Threading;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.RunFlow;
using DeadCells.VFX;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace DeadCells.BossDeath.Tests
{
    public sealed class DeathSoulAndStunTests
    {
        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();
        private GameObject _root;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("__DeathSoulAndStunTests");
            _created.Add(_root);
            Time.timeScale = 1f;
            DarkFantasyHud.SetVisible(true);
        }

        [TearDown]
        public void TearDown()
        {
            BossDamagePopup.ClearPoolForTests();
            if (_root != null)
            {
                DeathBossController[] bosses = _root.GetComponentsInChildren<DeathBossController>(true);
                for (int i = 0; i < bosses.Length; i++)
                {
                    bosses[i]?.Context?.DestroyPools();
                }
            }

            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_created[i]);
                }
            }

            _created.Clear();

            // Clean up any stray scene-root BossSubEntityPools from un-awoken EditMode bosses
            GameObject strayPool;
            while ((strayPool = GameObject.Find("BossSubEntityPools")) != null)
            {
                UnityEngine.Object.DestroyImmediate(strayPool);
            }

            Time.timeScale = 1f;
            DarkFantasyHud.SetVisible(true);
        }

        [Test]
        public void SoulTracker_StealsUpToSixOrbs_At2Point25OrbitRadius_AndResetsOnUltimateDetonation()
        {
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(0f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");
            DeathBossController boss = CreateBoss(
                player: player.Controller,
                bossPos: new Vector2(4f, 3.5f),
                out BossDeathData data,
                out DeathArenaBounds _,
                out _);

            boss.BeginCombat();
            boss.SetStageForTests(3, clearForcedAction: true);

            // Steal 1 orb at a time up to 6, then confirm 7th+ is capped at 6
            for (int i = 0; i < 8; i++)
            {
                boss.Context.Souls.StealSoul(1, boss.Context.HeroHeadPosition, boss.Context.CenterPosition);
            }

            Assert.AreEqual(6, boss.Context.Souls.SoulLevel);
            Assert.IsTrue(boss.Context.Souls.IsFull);
            Assert.AreEqual(6, boss.Context.Souls.ActiveOrbs.Count);

            // Hold AI selection during the 2.0s ease-in window so orbs settle onto the 2.25u orbit before Ultimate fires
            boss.Context.LockAi(2.5f);
            for (int i = 0; i < 100; i++)
            {
                boss.Tick(0.02f);
            }

            for (int i = 0; i < boss.Context.Souls.ActiveOrbs.Count; i++)
            {
                var orb = boss.Context.Souls.ActiveOrbs[i] as SoulOrbEntity;
                Assert.IsNotNull(orb);
                Assert.IsTrue(orb.IsEasedIn);
                Assert.AreEqual(2.25f, orb.OrbitRadius, 1e-4f);
                Assert.AreEqual(2.25f, orb.CurrentRadius, 1e-3f);
            }

            // Trigger SoulUltimate and run through chain grab + 7.0s charge to detonation
            boss.Context.ClearAiLock();
            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.SoulUltimate));
            StepUntil(() => boss.SoulUltimateState.Detonated, boss, maxSteps: 600, dt: 0.05f);

            Assert.IsTrue(boss.SoulUltimateState.Detonated);
            Assert.AreEqual(0, boss.Context.Souls.SoulLevel, "SoulLevel must reset to 0 on ultimate detonation.");
            Assert.AreEqual(0, boss.Context.Souls.ActiveOrbs.Count, "All orbiting SoulOrbs must be destroyed on detonation.");
        }

        [Test]
        public void SoulUltimate_SpawnsFourChainsAtExactOffsets_LocksChoke_BlocksStrayHits_AndDeals90PercentMaxHpBypassingIFrames()
        {
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(1f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");

            DeathBossController boss = CreateBoss(
                player: player.Controller,
                bossPos: new Vector2(5f, 3.5f),
                out _,
                out DeathArenaBounds bounds,
                out GameObject bossGo);

            // Wire camera, ultiDarkness (CanvasGroup fallback + world-space backdrop), BossHealthBarHud, BossScreenFlashOverlay, and HitStop
            GameObject camGo = CreateObject("TestCam");
            camGo.transform.position = new Vector3(2.5f, 3.0f, -10f);
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 7.2f;
            CameraFollow2D camFollow = camGo.AddComponent<CameraFollow2D>();
            BossDeathPlayerTestHarness.SetPrivateField(camFollow, "_target", player.PlayerGo.transform);
            BossDeathPlayerTestHarness.InvokePrivateMethod(camFollow, "Awake");
            boss.Context.CameraFollow = camFollow;

            GameObject darknessGo = CreateObject("UltiDarkness");
            CanvasGroup ultiDarkness = darknessGo.AddComponent<CanvasGroup>();
            ultiDarkness.alpha = 0f;
            boss.Context.UltiDarkness = ultiDarkness;

            GameObject backdropGo = CreateObject("UltiDarknessBackdrop");
            SpriteRenderer ultiBackdrop = backdropGo.AddComponent<SpriteRenderer>();
            Texture2D backdropTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            _created.Add(backdropTex);
            Sprite backdropSprite = Sprite.Create(backdropTex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f);
            _created.Add(backdropSprite);
            ultiBackdrop.sprite = backdropSprite;
            ultiBackdrop.color = new Color(0.024f, 0.016f, 0.055f, 0f);
            ultiBackdrop.enabled = false;
            boss.Context.UltiDarknessBackdrop = ultiBackdrop;

            GameObject bossHudGo = CreateObject("BossHud");
            CanvasGroup bossHudGroup = bossHudGo.AddComponent<CanvasGroup>();
            BossHealthBarHud bossHud = bossHudGo.AddComponent<BossHealthBarHud>();
            bossHud.Configure(bossHudGroup, null, null, null);
            bossHud.SetVisible(true, immediate: true);
            boss.Context.BossHealthBarHud = bossHud;

            GameObject flashGo = CreateObject("ScreenFlash");
            BossScreenFlashOverlay flash = flashGo.AddComponent<BossScreenFlashOverlay>();
            flash.Configure(null, flashGo.AddComponent<CanvasGroup>());
            boss.Context.ScreenFlashOverlay = flash;

            GameObject hitStopGo = CreateObject("HitStop");
            HitStop hitStop = hitStopGo.AddComponent<HitStop>();
            boss.Context.HitStop = hitStop;

            boss.BeginCombat();
            boss.SetStageForTests(3, clearForcedAction: true);
            boss.Context.Souls.StealSoul(6, boss.Context.HeroHeadPosition, boss.Context.CenterPosition);

            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.SoulUltimate));

            // Verify 4 chains spawned at exact Bounds.GetUltimateChainOrigin(0..3), with low chains strictly above FloorY (+1.25u, Death.hx:3071)
            Assert.AreEqual(4, boss.SoulUltimateState.SpawnedChainOrigins.Count);
            Assert.AreEqual(bounds.FloorY + 1.25f, boss.SoulUltimateState.SpawnedChainOrigins[0].y, 1e-4f);
            Assert.AreEqual(bounds.FloorY + 1.25f, boss.SoulUltimateState.SpawnedChainOrigins[1].y, 1e-4f);
            for (int i = 0; i < 4; i++)
            {
                Assert.AreEqual(bounds.GetUltimateChainOrigin(i), boss.SoulUltimateState.SpawnedChainOrigins[i]);
            }

            // Step until first chain grabs Player
            StepUntil(() => boss.SoulUltimateState.HasGrabbedPlayer, boss, maxSteps: 200, dt: 0.05f);
            Assert.IsTrue(boss.SoulUltimateState.HasGrabbedPlayer);
            Assert.IsTrue(player.Controller.IsInForcedLock, "Player must enter Choke lock on chain grab.");

            int expectedFacing = boss.SoulUltimateState.BossDestination.x >= player.PlayerGo.transform.position.x ? 1 : -1;
            Assert.AreEqual(expectedFacing, player.Context.FacingDirection, "Player must face Death's destination X during Choke.");
            Assert.IsFalse(DarkFantasyHud.IsVisible, "DarkFantasyHud must hide during Ultimate drain.");
            Assert.IsFalse(bossHud.IsVisible, "BossHealthBarHud must hide during Ultimate drain.");
            Assert.IsTrue(camFollow.IsFocusOverrideActive, "Camera focus override must engage during Ultimate drain.");
            Assert.AreEqual(7.2f, boss.SoulUltimateState.CachedBaseOrthoSize, 1e-4f);

            // Stray normal hit during Choke MUST be blocked (survival floor)
            Assert.IsFalse(player.Health.TakeDamage(new DamageInfo(35, 1, 2f, 0f, false, bossGo)),
                "Normal stray damage must be blocked while Player is locked in Choke.");
            Assert.AreEqual(100, player.Health.Current);

            // Boss must also be invulnerable during Ultimate drain
            int bossHpBefore = boss.Health.Current;
            Assert.IsFalse(boss.Health.TakeDamage(new DamageInfo(50, 1, 0f, 1.0f, false, player.PlayerGo)));
            Assert.AreEqual(bossHpBefore, boss.Health.Current);

            // Check darkness alpha progression on BOTH CanvasGroup and world-space SpriteRenderer backdrop:
            // at t = 1.4s of 7.0s (ratio = 0.2 -> clamp(0.6, 0.05, 1) = 0.6)
            for (int i = 0; i < 28; i++)
            {
                boss.Tick(0.05f);
                boss.FixedTick(0.05f);
            }

            float expectedDark = Mathf.Clamp((1.4f / 7.0f) * 3f, 0.05f, 1f);
            Assert.AreEqual(expectedDark, ultiDarkness.alpha, 0.05f);
            Assert.IsTrue(ultiBackdrop.enabled, "World-space UltiDarknessBackdrop must enable during Ultimate drain.");
            Assert.AreEqual(expectedDark * 0.93f, ultiBackdrop.color.a, 0.05f);
            Assert.AreEqual(camGo.transform.position.x, ultiBackdrop.transform.position.x, 1e-3f);
            Assert.AreEqual(camGo.transform.position.y, ultiBackdrop.transform.position.y, 1e-3f);

            // Grant Player i-frames (rolling invulnerability) just before detonation to prove Bypass* penetrates i-frames
            player.Context.IsInvulnerable = true;

            StepUntil(() => boss.SoulUltimateState.Detonated, boss, maxSteps: 200, dt: 0.05f);

            Assert.IsTrue(boss.SoulUltimateState.Detonated);
            Assert.IsFalse(player.Controller.IsInForcedLock, "EndChokeLock must run before detonation damage.");
            Assert.AreEqual(90, boss.SoulUltimateState.LastNukeDamageDealt);
            Assert.AreEqual(10, player.Health.Current, "90% of 100 Max HP must leave Player at 10 HP bypassing i-frames.");
            Assert.AreEqual(0f, ultiDarkness.alpha, 1e-4f);
            Assert.IsFalse(ultiBackdrop.enabled, "World-space UltiDarknessBackdrop must disable after detonation.");
            Assert.AreEqual(0f, ultiBackdrop.color.a, 1e-4f);
            Assert.IsTrue(DarkFantasyHud.IsVisible);
            Assert.IsTrue(bossHud.IsVisible);
            Assert.AreEqual(2.5f, boss.Context.AiLockRemaining, 1e-3f, "Post-ultimate AI lock must be 2.5s.");

            // Case 2: if Player.Health.Current <= nukeDamage (e.g. 80 <= 90), Player dies cleanly and Died fires
            int playerDiedCount = 0;
            player.Health.Died += _ => playerDiedCount++;
            boss.Context.ClearAiLock();
            boss.Context.Souls.StealSoul(6, boss.Context.HeroHeadPosition, boss.Context.CenterPosition);
            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.SoulUltimate));
            StepUntil(() => boss.SoulUltimateState.Detonated, boss, maxSteps: 300, dt: 0.05f);

            Assert.AreEqual(0, player.Health.Current);
            Assert.IsFalse(player.Health.IsAlive);
            Assert.AreEqual(1, playerDiedCount, "Ultimate detonation must cleanly kill Player and fire Health.Died when Current <= nukeDamage.");
        }

        [Test]
        public void SoulUltimate_WhenChainsMissAfter6SecondsOrPlayerDies_AbortsAndRestoresControlWithoutSoftLock()
        {
            // Part A: Chains miss (Player placed far outside chain reach within 6s) -> aborts cleanly after 6.0s
            BossDeathPlayerTestHarness farPlayer = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(500f, 0f));
            DeathBossController bossA = CreateBoss(
                player: farPlayer.Controller,
                bossPos: new Vector2(0f, 3.5f),
                out _,
                out _,
                out _);

            bossA.BeginCombat();
            bossA.SetStageForTests(3, clearForcedAction: true);
            bossA.Context.Souls.StealSoul(6, bossA.Context.HeroHeadPosition, bossA.Context.CenterPosition);

            Assert.IsTrue(bossA.TryDispatchActionState(DeathAction.SoulUltimate));
            for (int i = 0; i < 125; i++)
            {
                bossA.Tick(0.05f); // 6.25s total -> passes 6.0s timeout before chains can traverse 500u
            }

            Assert.IsTrue(bossA.SoulUltimateState.AbortedByTimeout, "Ultimate must abort after 6.0s chain miss timeout.");
            Assert.IsInstanceOf<DeathActionSelectState>(bossA.ActiveState);
            Assert.AreEqual(0, bossA.SoulUltimateState.ActiveChains.Count);
            Assert.IsFalse(farPlayer.Controller.IsInForcedLock);
            Assert.IsTrue(DarkFantasyHud.IsVisible, "Living player abort must restore DarkFantasyHud.");

            // Part B: Player dies mid-Ultimate drain -> aborts immediately without soft-locking boss or HUD
            BossDeathPlayerTestHarness playerB = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(0f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(playerB.Controller, "Start");
            DeathBossController bossB = CreateBoss(
                player: playerB.Controller,
                bossPos: new Vector2(3f, 3.5f),
                out _,
                out _,
                out GameObject bossBGo);

            GameObject darknessGo = CreateObject("UltiDarknessB");
            CanvasGroup ultiDarkness = darknessGo.AddComponent<CanvasGroup>();
            bossB.Context.UltiDarkness = ultiDarkness;

            bossB.BeginCombat();
            bossB.SetStageForTests(3, clearForcedAction: true);
            bossB.Context.Souls.StealSoul(6, bossB.Context.HeroHeadPosition, bossB.Context.CenterPosition);

            Assert.IsTrue(bossB.TryDispatchActionState(DeathAction.SoulUltimate));
            StepUntil(() => bossB.SoulUltimateState.HasGrabbedPlayer, bossB, maxSteps: 200, dt: 0.05f);
            Assert.IsTrue(playerB.Controller.IsInForcedLock);

            // Kill player externally via fatal damage
            playerB.Health.TakeDamage(new DamageInfo(999, 1, 0f, 0f, true, bossBGo, bypassDamageFilter: true, bypassInvulnerability: true));
            bossB.Tick(0.05f);

            Assert.IsTrue(bossB.SoulUltimateState.AbortedByPlayerDeathOrRunEnd);
            Assert.IsInstanceOf<DeathActionSelectState>(bossB.ActiveState);
            Assert.AreEqual(0f, ultiDarkness.alpha, 1e-4f);
            Assert.IsFalse(DarkFantasyHud.IsVisible, "Dead player abort must NEVER resurrect hidden DarkFantasyHud over DefeatScreen.");
            Assert.IsFalse(bossB.Context.IsInvulnerable);
        }

        [Test]
        public void ScytheThrow_CanBeInterruptedDuringCharge_EnablesSuperArmorAtExecute_FollowUpThreshold4Point5u_AndRecoversIfScytheDestroyed()
        {
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(-10f, 0f));
            DeathBossController boss = CreateBoss(
                player: player.Controller,
                bossPos: new Vector2(-12.75f, 3.5f),
                out _,
                out _,
                out _);

            float now = 10f;
            boss.Clock = () => now;
            boss.BeginCombat();
            boss.SetStageForTests(1, clearForcedAction: true);

            // 1. Enter ScytheThrow and reach Charge sub-phase -> MUST NOT have Super-Armor so stun interrupts cleanly
            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.ScytheThrow));
            StepUntil(() => boss.ScytheThrowState.CurrentSubPhase == DeathScytheThrowState.SubPhase.Charge, boss, maxSteps: 100, dt: 0.05f);

            Assert.IsTrue(boss.Context.IsChargingSkill);
            Assert.IsFalse(boss.HasSuperArmor, "ScytheThrow must NOT enable Super-Armor during charge.");

            float stunApplied = boss.TryApplyStun(2.0f);
            Assert.Greater(stunApplied, 0f, "Valid stun must interrupt ScytheThrow during charge.");
            Assert.IsInstanceOf<DeathStunnedState>(boss.ActiveState);

            // Recover from stun and advance clock past ScytheThrow cooldown
            boss.Tick(0.5f);
            now += 20f;
            boss.Context.ClearAiLock();

            // 2. Close range (< 4.5u): Player at (-10, 0), Boss at (-12.75, 3.5) -> dist ~ 3.87u < 4.5u => SoulBlast follow-up
            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.ScytheThrow));
            StepUntil(() => boss.ScytheThrowState.CurrentSubPhase == DeathScytheThrowState.SubPhase.PreFollowUpWait, boss, maxSteps: 200, dt: 0.05f);

            Assert.IsTrue(boss.HasSuperArmor, "ScytheThrow must enable Super-Armor at Execute.");
            Assert.IsNotNull(boss.Context.ActiveScythe, "ActiveScythe must be spawned at Execute.");
            Assert.AreEqual(DeathAction.SoulBlast, boss.ScytheThrowState.SelectedFollowUp,
                "When dist < 4.5u and SoulBlast is ready, ScytheThrow must select SoulBlast follow-up.");

            // Stun while Super-Armor is active MUST be ignored
            Assert.AreEqual(0f, boss.TryApplyStun(2.0f), 1e-5f);

            // Destroy ActiveScythe mid-flight before retrieval -> null guard must recover cleanly without soft-lock!
            UnityEngine.Object.DestroyImmediate(boss.Context.ActiveScythe);
            StepUntil(() => boss.ActiveState is DeathActionSelectState, boss, maxSteps: 200, dt: 0.05f);

            Assert.IsTrue(boss.ScytheThrowState.RecoveredFromDestroyedScythe,
                "ScytheThrow must detect destroyed ActiveScythe and recover cleanly.");
            Assert.IsFalse(boss.HasSuperArmor);
            Assert.IsInstanceOf<DeathActionSelectState>(boss.ActiveState);

            // 3. Far range (>= 4.5u): Player at (6, 0), Boss at (-12.75, 3.5) => SoulShot follow-up
            now += 20f;
            boss.Context.ClearAiLock();
            boss.Context.Motor.SnapTo(new Vector2(-12.75f, 3.5f));
            player.PlayerGo.transform.position = new Vector3(6f, 0f, 0f);

            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.ScytheThrow));
            StepUntil(() => boss.ScytheThrowState.CurrentSubPhase == DeathScytheThrowState.SubPhase.PreFollowUpWait, boss, maxSteps: 200, dt: 0.05f);

            Assert.AreEqual(DeathAction.SoulShot, boss.ScytheThrowState.SelectedFollowUp,
                "When dist >= 4.5u and SoulShot is ready, ScytheThrow must select SoulShot follow-up.");
        }

        [Test]
        public void SoulShot_FiresFiveShotsWithUnityPositiveYFanAngles_At0Point19sCadence()
        {
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(8f, 0f));
            DeathBossController boss = CreateBoss(
                player: player.Controller,
                bossPos: new Vector2(0f, 3.5f),
                out _,
                out _,
                out _);

            boss.BeginCombat();
            boss.SetStageForTests(1, clearForcedAction: true);

            // Facing Right (+1): -22.5, -7.5, +7.5, +22.5, +37.5 deg
            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.SoulShot));
            StepUntil(() => boss.ActiveState is DeathActionSelectState, boss, maxSteps: 200, dt: 0.05f);

            Assert.AreEqual(5, boss.SoulShotState.LastFiredAnglesRad.Count);
            float[] expectedRightDeg = { -22.5f, -7.5f, 7.5f, 22.5f, 37.5f };
            for (int i = 0; i < 5; i++)
            {
                Assert.AreEqual(expectedRightDeg[i], boss.SoulShotState.LastFiredAnglesRad[i] * Mathf.Rad2Deg, 1e-3f);
                Assert.AreEqual(i * 0.19f, boss.SoulShotState.LastFiredTimestamps[i], 1e-4f);
            }

            // Facing Left (-1): 202.5, 187.5, 172.5, 157.5, 142.5 deg
            boss.Context.ClearAiLock();
            boss.Context.ResetAllCooldowns();
            player.PlayerGo.transform.position = new Vector3(-8f, 0f, 0f);

            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.SoulShot));
            StepUntil(() => boss.ActiveState is DeathActionSelectState, boss, maxSteps: 200, dt: 0.05f);

            Assert.AreEqual(5, boss.SoulShotState.LastFiredAnglesRad.Count);
            float[] expectedLeftDeg = { 202.5f, 187.5f, 172.5f, 157.5f, 142.5f };
            for (int i = 0; i < 5; i++)
            {
                Assert.AreEqual(expectedLeftDeg[i], boss.SoulShotState.LastFiredAnglesRad[i] * Mathf.Rad2Deg, 1e-3f);
            }
        }

        [Test]
        public void BigScytheSweep_ChainsIntoBigScytheUpAtStage3_AndPlaysFauchageDownDeleteAtStage2()
        {
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(0f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");
            DeathBossController boss = CreateBoss(
                player: player.Controller,
                bossPos: new Vector2(2.25f, 3.5f),
                out _,
                out _,
                out _);

            boss.BeginCombat();

            // Stage 2: BigScytheAtkUp is LOCKED -> executes Down sweep only and plays fauchageDown_deleteSythe
            boss.SetStageForTests(2, clearForcedAction: true);
            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.BigScytheAttack));
            StepUntil(() => boss.ActiveState is DeathActionSelectState, boss, maxSteps: 200, dt: 0.05f);

            Assert.IsTrue(boss.BigScytheSweepState.ExecutedDownSweep);
            Assert.IsFalse(boss.BigScytheSweepState.ExecutedUpSweep, "Stage 2 must NOT chain into BigScytheAtkUp.");
            Assert.AreEqual("fauchageDown_deleteSythe", boss.BigScytheSweepState.LastDeleteClipName);
            Assert.AreEqual(1, boss.Context.Souls.SoulLevel, "Down sweep hitting Player must steal 1 SoulOrb.");

            // Verify warning pillar Y coordinate (floorY + 3.125u)
            Assert.AreEqual(3, boss.BigScytheSweepState.WarningPillarPositions.Count);
            Assert.AreEqual(3.125f, boss.BigScytheSweepState.WarningPillarPositions[0].y, 1e-4f);

            // Stage 3: BigScytheAtkUp is UNLOCKED -> chains Down -> 0.3s lock -> Up sweep -> fauchageUp_deleteSythe
            boss.Context.ClearAiLock();
            boss.Context.ResetAllCooldowns();
            boss.SetStageForTests(3, clearForcedAction: true);
            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.BigScytheAttack));
            StepUntil(() => boss.ActiveState is DeathActionSelectState, boss, maxSteps: 300, dt: 0.05f);

            Assert.IsTrue(boss.BigScytheSweepState.ExecutedDownSweep);
            Assert.IsTrue(boss.BigScytheSweepState.ExecutedUpSweep, "Stage 3 must chain into BigScytheAtkUp.");
            Assert.AreEqual("fauchageUp_deleteSythe", boss.BigScytheSweepState.LastDeleteClipName);
            Assert.AreEqual(3, boss.Context.Souls.SoulLevel, "Down + Up sweeps both hitting Player must steal 2 additional SoulOrbs.");
        }

        [Test]
        public void StunResistance_NormalHitsNeverStun_SuperArmorIgnoresStun_LinearDiminishingImmuneOnThirdHit()
        {
            DeathBossController boss = CreateBoss(
                player: null,
                bossPos: new Vector2(0f, 3.5f),
                out _,
                out _,
                out GameObject bossGo);

            float now = 0f;
            boss.Clock = () => now;
            boss.BeginCombat();
            boss.SetStageForTests(1, clearForcedAction: true);

            // Normal hit (Stun == 0): damages boss but NEVER enters DeathStunnedState
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(25, 1, 0f, stun: 0f, false, bossGo)));
            Assert.IsInstanceOf<DeathActionSelectState>(boss.ActiveState);

            // Super-Armor active: stun hit deals damage but ignores stun completely
            boss.Context.HasSuperArmor = true;
            Assert.AreEqual(0f, boss.TryApplyStun(2.0f), 1e-5f);
            Assert.IsInstanceOf<DeathActionSelectState>(boss.ActiveState);
            boss.Context.HasSuperArmor = false;

            // Hit 1 (t = 0s): 1.0x * (1 - 0.9) = 0.1x -> 2.0s raw = 0.20s effective
            Assert.AreEqual(0.20f, boss.TryApplyStun(2.0f), 1e-4f);
            Assert.IsInstanceOf<DeathStunnedState>(boss.ActiveState);
            boss.Tick(0.25f);

            // Hit 2 (t = 5s): 0.5x * 0.1 = 0.05x -> 2.0s raw = 0.10s effective; resets 10s window to t = 15s
            now = 5.0f;
            Assert.AreEqual(0.10f, boss.TryApplyStun(2.0f), 1e-4f);
            boss.Tick(0.15f);

            // Hit 3 (t = 9s < 15s): 0.0x immune, does NOT reset expiry
            now = 9.0f;
            Assert.AreEqual(0f, boss.TryApplyStun(2.0f), 1e-5f);
            Assert.IsNotInstanceOf<DeathStunnedState>(boss.ActiveState);

            // Still immune at t = 14.9s; resets after > 10s from Hit 2 (t = 15.1s)
            now = 14.9f;
            Assert.AreEqual(0f, boss.TryApplyStun(2.0f), 1e-5f);
            now = 15.1f;
            Assert.AreEqual(0.20f, boss.TryApplyStun(2.0f), 1e-4f);
        }

        [Test]
        public void Advisory3_StageScreamClearsStaleAiLock_AndStunnedStateTicksAiLockConcurrently()
        {
            DeathBossController boss = CreateBoss(
                player: null,
                bossPos: new Vector2(0f, 3.5f),
                out _,
                out _,
                out GameObject bossGo);

            boss.BeginCombat();
            boss.Context.LockAi(2.5f);
            Assert.AreEqual(2.5f, boss.Context.AiLockRemaining, 1e-4f);

            // Entering StageScream via 80% HP threshold must clear stale AI lock immediately
            int damageTo80Percent = Mathf.CeilToInt(boss.Health.Max * 0.2f);
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(damageTo80Percent, 1, 0f, 0f, false, bossGo)));
            Assert.IsInstanceOf<DeathStageScreamState>(boss.ActiveState);
            Assert.AreEqual(0f, boss.Context.AiLockRemaining, 1e-5f,
                "Advisory #3: DeathStageScreamState.Enter must clear stale AiLock.");

            boss.Tick(1.2f);
            Assert.IsInstanceOf<DeathActionSelectState>(boss.ActiveState);

            // Entering DeathStunnedState with active AI lock must tick AiLockRemaining concurrently
            boss.Context.LockAi(1.0f);
            float stunDur = boss.TryApplyStun(5.0f); // 0.5s effective stun
            Assert.AreEqual(0.5f, stunDur, 1e-4f);
            Assert.IsInstanceOf<DeathStunnedState>(boss.ActiveState);

            boss.Tick(0.3f);
            Assert.AreEqual(0.7f, boss.Context.AiLockRemaining, 1e-4f,
                "Advisory #3: DeathStunnedState.Tick must decrement AiLockRemaining concurrently.");
        }

        [Test]
        public void Advisory4_AbortAndLethalInterceptDuringUltimate_RestoresChokeCameraHudAndNonMenuHitStop()
        {
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(0f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");
            DeathBossController boss = CreateBoss(
                player: player.Controller,
                bossPos: new Vector2(3f, 3.5f),
                out _,
                out _,
                out _);

            GameObject camGo = CreateObject("CamAdv4");
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 7f;
            CameraFollow2D camFollow = camGo.AddComponent<CameraFollow2D>();
            BossDeathPlayerTestHarness.SetPrivateField(camFollow, "_target", player.PlayerGo.transform);
            BossDeathPlayerTestHarness.InvokePrivateMethod(camFollow, "Awake");
            boss.Context.CameraFollow = camFollow;

            GameObject darknessGo = CreateObject("DarkAdv4");
            CanvasGroup ultiDarkness = darknessGo.AddComponent<CanvasGroup>();
            boss.Context.UltiDarkness = ultiDarkness;

            GameObject backdropGo = CreateObject("BackdropAdv4");
            SpriteRenderer ultiBackdrop = backdropGo.AddComponent<SpriteRenderer>();
            ultiBackdrop.enabled = false;
            boss.Context.UltiDarknessBackdrop = ultiBackdrop;

            GameObject hitStopGo = CreateObject("HitStopAdv4");
            HitStop hitStop = hitStopGo.AddComponent<HitStop>();
            boss.Context.HitStop = hitStop;

            boss.BeginCombat();
            boss.SetStageForTests(3, clearForcedAction: true);
            boss.Context.Souls.StealSoul(6, boss.Context.HeroHeadPosition, boss.Context.CenterPosition);

            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.SoulUltimate));
            StepUntil(() => boss.SoulUltimateState.HasGrabbedPlayer, boss, maxSteps: 200, dt: 0.05f);
            Assert.IsTrue(ultiBackdrop.enabled, "World-space UltiDarknessBackdrop must be active during drain.");
            hitStop.Slow(2.0f, 0.25f);
            Assert.AreEqual(0.25f, Time.timeScale, 1e-4f);

            // AbortAndCleanup mid-Ultimate must release choke, darkness, camera, HUD, and cancel non-menu HitStop
            boss.AbortAndCleanup();

            Assert.IsFalse(player.Controller.IsInForcedLock);
            Assert.IsFalse(camFollow.IsFocusOverrideActive);
            Assert.AreEqual(0f, ultiDarkness.alpha, 1e-4f);
            Assert.IsFalse(ultiBackdrop.enabled);
            Assert.AreEqual(0f, ultiBackdrop.color.a, 1e-4f);
            Assert.IsTrue(DarkFantasyHud.IsVisible);
            Assert.AreEqual(1f, Time.timeScale, 1e-4f);
            Assert.IsFalse(boss.Context.IsInvulnerable);
        }

        [Test]
        public void Advisory5_PlayerRestoreDefaultPhysics_ClearsStaleJumpBuffer()
        {
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(0f, 0f));
            BossDeathPlayerTestHarness.SetPrivateField(player.Context, "_lastJumpPressedTime", Time.time);
            Assert.IsTrue(player.Context.JumpBuffered, "Jump buffer should be active prior to RestoreDefaultPhysics.");

            player.Context.RestoreDefaultPhysics();
            Assert.IsFalse(player.Context.JumpBuffered,
                "Advisory #5: RestoreDefaultPhysics must call ClearJumpBuffer() so buffered jump never fires after lock.");
        }

        [Test]
        public void DefeatSequence_CompletesAllBeatsOnUnscaledWait_AndSupportsHoldToSkipAndCancelCleanup()
        {
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(0f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");
            DeathBossController boss = CreateBoss(
                player: player.Controller,
                bossPos: new Vector2(-4f, 4f),
                out _,
                out DeathArenaBounds bounds,
                out _);

            GameObject wallGo = CreateObject("ArenaWall");
            DeathArenaWall wall = wallGo.AddComponent<DeathArenaWall>();
            wall.Close(animate: false);
            boss.Context.ArenaWalls = new[] { wall };

            GameObject doorGo = CreateObject("BossDoor");
            BoxCollider2D bossDoor = doorGo.AddComponent<BoxCollider2D>();
            bossDoor.enabled = true;
            boss.Context.BossDoor = bossDoor;

            GameObject hitStopGo = CreateObject("DefeatHitStop");
            HitStop hitStop = hitStopGo.AddComponent<HitStop>();
            boss.Context.HitStop = hitStop;

            GameObject lightningGo = CreateObject("DefeatLightning");
            LineRenderer primaryBolt = CreateObject("PrimaryBolt").AddComponent<LineRenderer>();
            LineRenderer branchL = CreateObject("BranchL").AddComponent<LineRenderer>();
            LineRenderer branchR = CreateObject("BranchR").AddComponent<LineRenderer>();
            SpriteRenderer beamSr = CreateObject("BeamGlow").AddComponent<SpriteRenderer>();
            SpriteRenderer haloSr = CreateObject("ImpactHalo").AddComponent<SpriteRenderer>();
            DeathDefeatLightningFx lightningFx = lightningGo.AddComponent<DeathDefeatLightningFx>();
            lightningFx.Configure(primaryBolt, branchL, branchR, beamSr, haloSr, strikeLight: null, hitStop: hitStop);
            boss.Context.DefeatLightningFx = lightningFx;

            boss.BeginCombat();
            boss.DefeatState.WaitUnscaled = (_, ct) =>
            {
                ct.ThrowIfCancellationRequested();
                return BossUnscaledWait.Completed();
            };

            // 1. Normal completion through all beats (including Player lock during finale & sky-vortex lightning strike!)
            bool sawPlayerLockedDuringDefeat = false;
            boss.DefeatState.WaitUnscaled = (_, ct) =>
            {
                ct.ThrowIfCancellationRequested();
                if (player.Controller.IsInScriptedSequence)
                {
                    sawPlayerLockedDuringDefeat = true;
                }

                return BossUnscaledWait.Completed();
            };

            Awaitable run = boss.RunDefeatSequenceAsync(CancellationToken.None);
            Assert.IsTrue(run.IsCompleted);
            Assert.IsTrue(boss.DefeatState.IsSequenceCompleted);
            Assert.IsFalse(boss.DefeatState.WasSkipped);
            Assert.IsTrue(sawPlayerLockedDuringDefeat, "DeathDefeatState must lock Player via EnterTransitionLock during finale.");
            Assert.IsFalse(player.Controller.IsInScriptedSequence, "DeathDefeatState must unlock Player cleanly on completion.");
            Assert.IsTrue(boss.DefeatState.LightningFired, "Unskipped Beat 7 must fire sky-vortex lightning.");
            Assert.IsTrue(lightningFx.IsActive, "DeathDefeatLightningFx must activate at Beat 7.");
            Assert.IsTrue(primaryBolt.enabled, "Primary lightning LineRenderer must enable at Beat 7.");
            Assert.AreEqual(12, primaryBolt.positionCount);
            lightningFx.TickUnscaled(DeathDefeatLightningFx.DefaultStrikeDurationSeconds + 0.1f);
            Assert.IsFalse(lightningFx.IsActive, "Lightning VFX must decay and disable after duration.");
            Assert.IsFalse(wall.IsClosed);
            Assert.IsFalse(bossDoor.enabled);
            Assert.IsTrue(boss.Context.IsBossCorpseOnGround, "Boss corpse must rest visibly on FloorY after Phase 1 defeat lightning.");
            Assert.IsFalse(boss.Context.IsBossVisualHidden, "Boss corpse visual must remain visible on the floor for Phase 2 hook.");
            Assert.AreEqual(bounds.FloorY + 0.55f, boss.Context.CenterPosition.y, 0.05f);
            Assert.AreEqual(bounds.BossSpotPosition + new Vector2(0f, 2.25f), boss.DefeatState.DefeatFlightTarget);
            Assert.IsTrue(player.Controller.IsPostCutsceneGraceActive);

            // 2. Hold-to-Skip (0.6s via PlayerInputReader.IsSkipHeld) snaps clean & resets non-menu HitStop + lightning
            wall.Close(animate: false);
            bossDoor.enabled = true;
            boss.Context.SetBossCorpseOnGround(false, bounds.FloorY);
            boss.Context.SetBossVisualVisible(true);
            lightningFx.PlayStrike(Vector2.zero, new Vector2(3f, 6f));
            hitStop.Slow(1.5f, 0.35f);
            player.Input.SetSkipHeldForTests(true);

            Awaitable skippedRun = boss.RunDefeatSequenceAsync(CancellationToken.None);
            Assert.IsTrue(skippedRun.IsCompleted);
            Assert.IsTrue(boss.DefeatState.WasSkipped);
            Assert.IsFalse(lightningFx.IsActive, "Hold-to-Skip must immediately clear active lightning VFX.");
            Assert.IsFalse(wall.IsClosed);
            Assert.IsFalse(bossDoor.enabled);
            Assert.IsTrue(boss.Context.IsBossCorpseOnGround, "Skipped defeat must snap Boss corpse cleanly onto FloorY.");
            Assert.IsFalse(boss.Context.IsBossVisualHidden);
            Assert.AreEqual(1f, Time.timeScale, 1e-4f);
            player.Input.SetSkipHeldForTests(false);

            // 3. Cancellation mid-sequence snaps cleanup and restores Time.timeScale = 1f
            wall.Close(animate: false);
            bossDoor.enabled = true;
            hitStop.Slow(1.5f, 0.35f);
            using var cts = new CancellationTokenSource();
            int waitCalls = 0;
            boss.DefeatState.WaitUnscaled = (_, ct) =>
            {
                waitCalls++;
                if (waitCalls == 2)
                {
                    cts.Cancel();
                }

                ct.ThrowIfCancellationRequested();
                return BossUnscaledWait.Completed();
            };

            Assert.Throws<OperationCanceledException>(() =>
            {
                Awaitable cancelled = boss.RunDefeatSequenceAsync(cts.Token);
                cancelled.GetAwaiter().GetResult();
            });

            Assert.IsFalse(wall.IsClosed);
            Assert.IsFalse(bossDoor.enabled);
            Assert.AreEqual(1f, Time.timeScale, 1e-4f);
        }

        [Test]
        public void ScytheCombo_HitsFrontRectStealsSoul_AndChainsToScytheThrowAtHalfCharge()
        {
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(-10f, 1.5f));
            DeathBossController boss = CreateBoss(
                player: player.Controller,
                bossPos: new Vector2(-12.75f, 3.5f),
                out _,
                out _,
                out _);

            // Force RandomRange to return 0.1 (< 0.5 chain probability)
            boss.RandomRange = (min, max) => min + (max - min) * 0.1f;
            boss.BeginCombat();
            boss.SetStageForTests(3, clearForcedAction: true);

            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.ScytheCombo));

            StepUntil(() => boss.ActiveState is DeathScytheThrowState, boss, maxSteps: 400, dt: 0.05f);

            Assert.IsInstanceOf<DeathScytheThrowState>(boss.ActiveState);
            Assert.IsTrue(boss.ScytheThrowState.WasChainedFromCombo);
            Assert.GreaterOrEqual(boss.Context.Souls.SoulLevel, 1,
                "ScytheCombo passing through Player must steal at least 1 SoulOrb.");
        }

        [Test]
        public void StageEscalationSoulHarvest_AndSoulBlastHit_GuaranteeChainBindTrigger()
        {
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(0f, 1.5f));
            DeathBossController boss = CreateBoss(
                player: player.Controller,
                bossPos: new Vector2(0f, 3.0f),
                out BossDeathData data,
                out DeathArenaBounds _,
                out GameObject bossGo);

            // Configure data-driven stage harvest = 2 (matching tuned BossDeathData.asset)
            var soData = new UnityEditor.SerializedObject(data);
            soData.FindProperty("_ultimate").FindPropertyRelative("_soulsHarvestedOnStageEscalation").intValue = 2;
            soData.ApplyModifiedPropertiesWithoutUndo();

            boss.BeginCombat();
            Assert.AreEqual(0, boss.Context.Souls.SoulLevel);

            // Crossing Stage 1 (80%), Stage 2 (60%), Stage 3 (30%) harvests 2 + 2 + 2 = 6/6 souls even if player dodges all attacks!
            int maxHp = boss.Health.Max;
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(Mathf.CeilToInt(maxHp * 0.25f), 1, 0f, 0f, false, bossGo)));
            Assert.AreEqual(2, boss.Context.Souls.SoulLevel);
            boss.Tick(1.2f);
            Assert.AreEqual(DeathAction.ScytheThrow, boss.ChooseNextAction(5f)); // consume stage 1 forced action

            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(Mathf.CeilToInt(maxHp * 0.25f), 1, 0f, 0f, false, bossGo)));
            Assert.AreEqual(4, boss.Context.Souls.SoulLevel);
            boss.Tick(1.2f);
            Assert.AreEqual(DeathAction.BigScytheAttack, boss.ChooseNextAction(5f)); // consume stage 2 forced action

            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(Mathf.CeilToInt(maxHp * 0.25f), 1, 0f, 0f, false, bossGo)));
            Assert.AreEqual(6, boss.Context.Souls.SoulLevel, "Boss must reach 6/6 souls by Stage 3 so every fight guarantees SoulUltimate chain bind.");
            Assert.IsTrue(boss.Context.Souls.IsFull);
            boss.Tick(1.2f);
            Assert.AreEqual(DeathAction.ScytheCombo, boss.ChooseNextAction(5f)); // consume stage 3 forced action
            Assert.AreEqual(DeathAction.SoulUltimate, boss.ChooseNextAction(5f), "Once Stage 3 forced action finishes, Boss must immediately unleash SoulUltimate 4-chain bind.");
        }

        [Test]
        public void HomingSoulProjectile_PooledReuse_ClearsTrailAndSyncsPositionBeforeActivate()
        {
            GameObject projGo = CreateObject("PooledHomingSoul");
            projGo.transform.position = new Vector3(-11f, 6f, 0f);
            TrailRenderer trail = projGo.AddComponent<TrailRenderer>();
            HomingSoulProjectile proj = projGo.AddComponent<HomingSoulProjectile>();
            proj.AutoTickInUnityLifecycle = false;
            proj.DestroyGameObjectOnFinish = false;

            bool releasedToPool = false;
            proj.SetPoolRelease(_ => releasedToPool = true);

            // Seed trail vertices at previous death position, then return to pool
            trail.AddPosition(new Vector3(-11f, 6f, 0f));
            trail.AddPosition(new Vector3(-6f, 4f, 0f));
            Assert.Greater(trail.positionCount, 0);

            proj.ReturnToPool();
            Assert.IsTrue(releasedToPool);
            Assert.IsFalse(projGo.activeSelf);
            Assert.AreEqual(0, trail.positionCount, "ReturnToPool must clear TrailRenderer vertices.");

            // Leave inactive projectile at old position, then Initialize at a new origin across the arena
            projGo.transform.position = new Vector3(-11f, 6f, 0f);
            proj.Initialize(
                originPos: new Vector2(8f, 3f),
                initialAngleRad: 0f,
                initialSpeedUnitsPerSec: HomingSoulProjectile.DefaultInitialSpeedUnitsPerSec,
                lifetime: 1.5f,
                damage: 12,
                target: null,
                targetMask: 0);

            Assert.IsTrue(projGo.activeSelf);
            Assert.AreEqual(8f, projGo.transform.position.x, 1e-4f);
            Assert.AreEqual(3f, projGo.transform.position.y, 1e-4f);
            Assert.AreEqual(0, trail.positionCount, "Pooled Initialize must sync position and clear trail with zero streak.");

            // Re-initializing an already-active projectile must also flush stale trail points
            trail.AddPosition(new Vector3(8f, 3f, 0f));
            trail.AddPosition(new Vector3(10f, 3f, 0f));
            Assert.Greater(trail.positionCount, 0);

            proj.Initialize(
                originPos: new Vector2(-4f, 5f),
                initialAngleRad: Mathf.PI,
                initialSpeedUnitsPerSec: HomingSoulProjectile.DefaultInitialSpeedUnitsPerSec,
                lifetime: 1.5f,
                damage: 12,
                target: null,
                targetMask: 0);

            Assert.AreEqual(-4f, projGo.transform.position.x, 1e-4f);
            Assert.AreEqual(5f, projGo.transform.position.y, 1e-4f);
            Assert.AreEqual(0, trail.positionCount, "Active re-Initialize must flush stale TrailRenderer vertices.");
        }

        [Test]
        public void SoulUltimate_OnChainGrab_KeepsDarknessAtLeast0Point22_AndConvergesAllFourChainsWithoutOrbiting()
        {
            // Place Player near the right arena side so the closest chain grabs first while far chains are still flying
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(10f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");
            DeathBossController boss = CreateBoss(
                player: player.Controller,
                bossPos: new Vector2(0f, 3.5f),
                out _,
                out _,
                out _);

            GameObject darknessGo = CreateObject("UltiDarknessRegression");
            CanvasGroup ultiDarkness = darknessGo.AddComponent<CanvasGroup>();
            boss.Context.UltiDarkness = ultiDarkness;

            boss.BeginCombat();
            boss.SetStageForTests(3, clearForcedAction: true);
            boss.Context.Souls.StealSoul(6, boss.Context.HeroHeadPosition, boss.Context.CenterPosition);

            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.SoulUltimate));
            Assert.AreEqual(DeathSoulUltimateState.SummonDarknessAlpha, boss.SoulUltimateState.CurrentDarknessAlpha, 1e-4f);

            StepUntil(() => boss.SoulUltimateState.HasGrabbedPlayer, boss, maxSteps: 200, dt: 0.02f);
            Assert.IsTrue(boss.SoulUltimateState.HasGrabbedPlayer);

            // Darkness must NEVER flash brighter (0.22 -> 0.05) on grab or early ChargingDrain ticks
            Assert.GreaterOrEqual(boss.SoulUltimateState.CurrentDarknessAlpha, 0.22f - 1e-4f,
                "CurrentDarknessAlpha must stay >= 0.22 on chain grab.");
            Assert.GreaterOrEqual(ultiDarkness.alpha, 0.22f - 1e-4f);

            int ungrabbedCount = 0;
            for (int i = 0; i < boss.SoulUltimateState.ActiveChains.Count; i++)
            {
                DeathChainEntity chain = boss.SoulUltimateState.ActiveChains[i];
                Assert.IsNotNull(chain);
                if (!chain.HasGrabbed)
                {
                    ungrabbedCount++;
                    Assert.AreEqual(0f, chain.MaxTurnRateDegPerSec, 1e-5f,
                        "Remaining ungrabbed chains must drop turn-rate cap to 0 for direct convergence.");
                    Assert.IsFalse(chain.HonorTargetInvulnerability,
                        "Remaining ungrabbed chains must ignore target invulnerability after initial bind.");
                    Assert.GreaterOrEqual(chain.SpeedUnitsPerSec, 38f - 1e-4f,
                        "Remaining ungrabbed chains must accelerate to >= 38 u/s to lock taut promptly.");
                }
            }

            Assert.GreaterOrEqual(ungrabbedCount, 2, "Expected at least 2 far chains still ungrabbed when nearest chain binds.");

            // Early ChargingDrain tick must also stay >= 0.22f
            boss.Tick(0.05f);
            boss.FixedTick(0.05f);
            Assert.GreaterOrEqual(boss.SoulUltimateState.CurrentDarknessAlpha, 0.22f - 1e-4f,
                "Early ChargingDrain tick must keep CurrentDarknessAlpha >= 0.22.");

            // Within 1.0s of direct convergence, all 4/4 chains must lock straight onto HeroCenterPosition
            for (int i = 0; i < 20; i++)
            {
                boss.Tick(0.05f);
                boss.FixedTick(0.05f);
            }

            Assert.AreEqual(4, boss.SoulUltimateState.ActiveChains.Count);
            for (int i = 0; i < boss.SoulUltimateState.ActiveChains.Count; i++)
            {
                DeathChainEntity chain = boss.SoulUltimateState.ActiveChains[i];
                Assert.IsTrue(chain.HasGrabbed, $"Chain #{i} must lock onto Hero without orbiting.");
                Assert.LessOrEqual(Vector2.Distance(chain.TipPosition, boss.Context.HeroCenterPosition), 0.1f);
            }
        }

        [Test]
        public void DefeatSequence_EarlySkipSnapsFacingRightAndDeathLoop_AndNormalDefeatWaitsPositivePostSlamJingleLead()
        {
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(-6f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");

            BossDeathData data = ScriptableObject.CreateInstance<BossDeathData>();
            _created.Add(data);
            AudioClip winJingleClip = AudioClip.Create("TestWinJingle", 64, 1, 22050, false);
            _created.Add(winJingleClip);
            var soData = new UnityEditor.SerializedObject(data);
            soData.FindProperty("_audio").FindPropertyRelative("_bossWinJingleSfx").objectReferenceValue = winJingleClip;
            soData.ApplyModifiedPropertiesWithoutUndo();

            GameObject boundsGo = CreateObject("DefeatBoundsReg");
            DeathArenaBounds bounds = boundsGo.AddComponent<DeathArenaBounds>();
            bounds.ConfigureFallbackBounds(-12.75f, 12.75f, 0f, 15f);

            GameObject bossGo = CreateObject("BossDeathDefeatReg");
            bossGo.transform.position = new Vector3(3f, 4f, 0f);
            bossGo.AddComponent<Health>();
            AudioSource sfxSource = bossGo.AddComponent<AudioSource>();

            GameObject visualGo = new GameObject("Visual");
            visualGo.transform.SetParent(bossGo.transform, false);
            SpriteRenderer visualSr = visualGo.AddComponent<SpriteRenderer>();

            DeathBossController boss = bossGo.AddComponent<DeathBossController>();
            boss.AutoStepInUnityLifecycle = false;
            BossDeathPlayerTestHarness.SetPrivateField(boss, "_visualRenderer", visualSr);
            BossDeathPlayerTestHarness.SetPrivateField(boss, "_sfxSource", sfxSource);
            boss.InitializeForTests(data, bounds, player.Controller);

            // Part 1: Early Hold-to-Skip while Boss is facing LEFT (-1) and idle must snap facing +1 and death_loop before corpse freeze
            boss.BeginCombat();
            boss.Context.Motor.SetFacing(-1);
            boss.Context.Animator.SetFacing(-1);
            boss.Context.Animator.PlayState("idle");
            Assert.AreEqual(-1, boss.Context.Motor.FacingDirection);
            Assert.IsTrue(visualSr.flipX);

            boss.DefeatState.WaitUnscaled = (_, ct) =>
            {
                ct.ThrowIfCancellationRequested();
                return BossUnscaledWait.Completed();
            };

            player.Input.SetSkipHeldForTests(true);
            Awaitable skipped = boss.RunDefeatSequenceAsync(CancellationToken.None);
            Assert.IsTrue(skipped.IsCompleted);
            Assert.IsTrue(boss.DefeatState.WasSkipped);
            Assert.IsTrue(boss.Context.IsBossCorpseOnGround);
            Assert.AreEqual(1, boss.Context.Motor.FacingDirection, "Early-skip must snap Boss corpse facing to +1.");
            Assert.IsFalse(visualSr.flipX, "Early-skip must align SpriteRenderer.flipX with facing +1.");
            Assert.AreEqual("death_loop", boss.Context.Animator.CurrentClipName,
                "Early-skip must play death_loop before freezing corpse pose on FloorY.");
            player.Input.SetSkipHeldForTests(false);

            // Part 2: Unskipped defeat must observe a real positive ~0.35s wait AFTER corpse hits FloorY and BEFORE BossWinJingleSfx plays
            boss.BeginCombat();
            float postCorpsePreJingleWait = 0f;
            boss.DefeatState.WaitUnscaled = (seconds, ct) =>
            {
                ct.ThrowIfCancellationRequested();
                if (boss.Context.IsBossCorpseOnGround && !boss.DefeatState.PlayedWinJingle)
                {
                    postCorpsePreJingleWait += seconds;
                }

                return BossUnscaledWait.Completed();
            };

            Awaitable normalRun = boss.RunDefeatSequenceAsync(CancellationToken.None);
            Assert.IsTrue(normalRun.IsCompleted);
            Assert.IsTrue(boss.DefeatState.IsSequenceCompleted);
            Assert.IsTrue(boss.DefeatState.PlayedWinJingle);
            Assert.AreEqual(DeathDefeatState.PostCorpseSlamToWinJingleDelaySeconds,
                boss.DefeatState.LastPostCorpseSlamJingleLeadSeconds, 1e-4f);
            Assert.GreaterOrEqual(postCorpsePreJingleWait, 0.34f,
                "Beat 7 must wait a real audible ~0.35s post-corpse-slam lead before ringing BossWinJingleSfx.");
        }

        [Test]
        public void BossArenaContactShadow_SuppressesStageRimWhenCorpseOnGround_WhileKeepingShadowActive()
        {
            DeathBossController boss = CreateBoss(
                player: null,
                bossPos: new Vector2(0f, 3.5f),
                out _,
                out DeathArenaBounds bounds,
                out GameObject bossGo);

            boss.BeginCombat();
            boss.SetStageForTests(3, clearForcedAction: true);

            GameObject shadowGo = CreateObject("BossContactShadowReg");
            SpriteRenderer shadowSr = shadowGo.AddComponent<SpriteRenderer>();
            GameObject rimGo = new GameObject("StageRim");
            rimGo.transform.SetParent(shadowGo.transform, false);
            SpriteRenderer rimSr = rimGo.AddComponent<SpriteRenderer>();

            BossArenaContactShadow contactShadow = shadowGo.AddComponent<BossArenaContactShadow>();
            contactShadow.Configure(
                target: bossGo.transform,
                shadowRenderer: shadowSr,
                floorY: bounds.FloorY,
                platformTopY: 3.75f,
                usePlatformAnchoring: false,
                targetFootOffsetY: 2.0625f,
                groundedScale: new Vector2(0.8f, 0.2f),
                groundedAlpha: 0.65f,
                minAlpha: 0.15f,
                maxHeightUnits: 6f,
                baseColor: Color.black,
                bossStageSource: boss,
                stageRimRenderer: rimSr);

            contactShadow.SyncNow(1.0f);
            Assert.IsTrue(shadowSr.enabled, "Contact shadow must be enabled while Boss is alive.");
            Assert.IsTrue(rimSr.enabled, "Stage 3 floor rim must be enabled while Boss is alive.");

            boss.Context.SetBossCorpseOnGround(true, bounds.FloorY);
            contactShadow.SyncNow(1.5f);
            Assert.IsTrue(shadowSr.enabled, "Grounded contact shadow must remain enabled beneath fallen Boss corpse.");
            Assert.IsFalse(rimSr.enabled, "Stage 3 pulsing floor rim must disable when IsBossCorpseOnGround is true.");

            boss.Context.SetBossCorpseOnGround(false, bounds.FloorY);
            contactShadow.SyncNow(2.0f);
            Assert.IsTrue(rimSr.enabled, "Stage floor rim must re-enable once Boss leaves corpse pose.");
        }

        [Test]
        public void BigScytheSweep_TracksAndSuppressesBeamAndPillarVfx_OnRepulseAndExit()
        {
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(6f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");
            DeathBossController boss = CreateBoss(
                player: player.Controller,
                bossPos: new Vector2(0f, 3.5f),
                out BossDeathData data,
                out _,
                out _);

            GameObject vfxGo = CreateObject("BigScytheVfxSpawner");
            VfxSpawner vfxSpawner = vfxGo.AddComponent<VfxSpawner>();
            Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            _created.Add(tex);
            Sprite sp = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 32f);
            _created.Add(sp);

            VfxDefinition loopDef = VfxDefinition.Create("TestSweepLoop", new[] { sp }, fps: 1f, scale: 1f, sortingOrder: 5, prewarmCount: 3);
            VfxDefinition gradDef = VfxDefinition.Create("TestSweepGrad", new[] { sp }, fps: 24f, scale: 1f, sortingOrder: 4, prewarmCount: 3);
            VfxDefinition beamDef = VfxDefinition.Create("TestSweepBeam", new[] { sp }, fps: 18f, scale: 1f, sortingOrder: 6, prewarmCount: 3);
            _created.Add(loopDef);
            _created.Add(gradDef);
            _created.Add(beamDef);

            var soData = new UnityEditor.SerializedObject(data);
            UnityEditor.SerializedProperty vfxProp = soData.FindProperty("_vfx");
            vfxProp.FindPropertyRelative("_bigScythePreshotLoopVfx").objectReferenceValue = loopDef;
            vfxProp.FindPropertyRelative("_bigScythePreshotGradientVfx").objectReferenceValue = gradDef;
            vfxProp.FindPropertyRelative("_bigScythePreshotBeamVfx").objectReferenceValue = beamDef;
            soData.ApplyModifiedPropertiesWithoutUndo();
            boss.Context.Vfx = vfxSpawner;

            boss.BeginCombat();
            boss.SetStageForTests(3, clearForcedAction: true);
            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.BigScytheAttack));
            StepUntil(() => boss.BigScytheSweepState.CurrentSubPhase == DeathBigScytheSweepState.SubPhase.ChargeDown, boss, maxSteps: 120, dt: 0.05f);

            PooledVfx initialPillar0 = boss.BigScytheSweepState.ActiveWarningPillarVfx[0];
            Assert.IsNotNull(initialPillar0, "ChargeDown must spawn looping ground preshot bubble handles.");
            Assert.IsTrue(initialPillar0.gameObject.activeSelf, "Looping warning pillar must stay active during ChargeDown.");

            // Step 0.60s past the old 0.55s repulse flicker interval -> looping pillar persists smoothly WITHOUT strobing/respawning
            for (int i = 0; i < 12; i++)
            {
                boss.Tick(0.05f);
            }

            Assert.AreSame(initialPillar0, boss.BigScytheSweepState.ActiveWarningPillarVfx[0],
                "Looping preshot bubble handle must persist continuously across 0.60s without flicker-respawning.");
            Assert.IsTrue(initialPillar0.gameObject.activeSelf, "Looping preshot bubble must stay active throughout ChargeDown.");

            // Step into ExecuteDown -> charge bubbles cleanly release via StopAndRelease() and vertical gradient danger column spawns!
            StepUntil(() => boss.BigScytheSweepState.ExecutedDownSweep, boss, maxSteps: 80, dt: 0.05f);
            Assert.IsFalse(initialPillar0.gameObject.activeSelf, "ExecuteDown must release looping preshot bubbles via StopAndRelease().");
            Assert.IsNull(boss.BigScytheSweepState.ActiveWarningPillarVfx[0]);

            PooledVfx activeGradColumn = boss.BigScytheSweepState.ActiveWarningBeamVfx[0];
            Assert.IsNotNull(activeGradColumn, "ExecuteDown must spawn vertical gradient danger column into ActiveWarningBeamVfx[0].");
            Assert.IsTrue(activeGradColumn.gameObject.activeSelf);

            // Exiting the state cleanly releases all active warning pillars and danger column handles via StopAndRelease()
            boss.AbortAndCleanup();
            Assert.IsFalse(activeGradColumn.gameObject.activeSelf, "State exit must release active danger column via StopAndRelease().");
            Assert.IsNull(boss.BigScytheSweepState.ActiveWarningPillarVfx[0]);
            Assert.IsNull(boss.BigScytheSweepState.ActiveWarningBeamVfx[0]);
        }

        [Test]
        public void CorpsePoseAndAbortCleanup_RestoreBossRimLightAndCloakWispsBaseline()
        {
            DeathBossController boss = CreateBoss(
                player: null,
                bossPos: new Vector2(0f, 3.5f),
                out _,
                out DeathArenaBounds bounds,
                out GameObject bossGo);

            GameObject rimGo = new GameObject("BossRimLight");
            rimGo.transform.SetParent(bossGo.transform, false);
            Light2D rimLight = rimGo.AddComponent<Light2D>();
            rimLight.lightType = Light2D.LightType.Point;
            Color baselineColor = new Color32(126, 239, 255, 255);
            rimLight.color = baselineColor;
            rimLight.pointLightOuterRadius = 4.2f;
            rimLight.intensity = 1.15f;

            GameObject wispsGo = new GameObject("CloakWisps");
            wispsGo.transform.SetParent(bossGo.transform, false);
            ParticleSystem cloakWisps = wispsGo.AddComponent<ParticleSystem>();
            var emission = cloakWisps.emission;
            emission.rateOverTime = 8f;

            boss.Context.BossRimLight = rimLight;
            boss.Context.CloakWisps = cloakWisps;
            BossDeathPlayerTestHarness.SetPrivateField(boss, "_bossRimLight", rimLight);
            BossDeathPlayerTestHarness.SetPrivateField(boss, "_cloakWisps", cloakWisps);

            boss.Context.SetBossCorpseOnGround(true, bounds.FloorY);
            Assert.AreEqual(2.8f, rimLight.pointLightOuterRadius, 1e-4f);
            Assert.AreEqual(3f, cloakWisps.emission.rateOverTime.constant, 1e-4f);

            boss.Context.SetBossCorpseOnGround(false, bounds.FloorY);
            Assert.AreEqual(baselineColor, rimLight.color);
            Assert.AreEqual(4.2f, rimLight.pointLightOuterRadius, 1e-4f);
            Assert.AreEqual(8f, cloakWisps.emission.rateOverTime.constant, 1e-4f);

            // Entering corpse pose at Stage 3 then AbortAndCleanup must restore Stage 3 aura cleanly
            boss.BeginCombat();
            boss.SetStageForTests(3, clearForcedAction: true);
            boss.Context.SetBossCorpseOnGround(true, bounds.FloorY);
            boss.AbortAndCleanup();
            Assert.AreEqual(4.6f, rimLight.pointLightOuterRadius, 1e-4f);
            Assert.AreEqual(16f, cloakWisps.emission.rateOverTime.constant, 1e-4f);
        }

        [Test]
        public void BossSubEntityPools_CreatedAtSceneRoot_NotParentedUnderMovingBoss()
        {
            DeathBossController boss = CreateBoss(
                player: null,
                bossPos: new Vector2(0f, 3.5f),
                out _,
                out _,
                out GameObject bossGo);

            DeathSickleEntity sickle = boss.Context.SpawnSickle(new Vector2(2f, 3f));
            Assert.IsNotNull(sickle);

            Transform poolRootTr = sickle.transform.parent;
            Assert.IsNotNull(poolRootTr, "DeathContext must allocate BossSubEntityPools container for pooled sub-entities.");
            GameObject poolRoot = poolRootTr.gameObject;
            Assert.AreEqual("BossSubEntityPools", poolRoot.name);
            Assert.IsNull(poolRootTr.parent,
                "BossSubEntityPools MUST live at scene root (parent == null) so moving Boss_Death never drags paused sub-entities (VFX-14).");
            Assert.AreNotSame(bossGo.transform, poolRootTr.parent);

            boss.Context.DestroyPools();
            Assert.IsTrue(poolRoot == null, "DestroyPools must cleanly destroy scene-root BossSubEntityPools.");
        }

        [Test]
        public void DeathSoulShotState_DoesNotDoubleFlipMuzzleVfxWhenFacingLeft()
        {
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(-6f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");
            DeathBossController boss = CreateBoss(
                player: player.Controller,
                bossPos: new Vector2(0f, 3.5f),
                out BossDeathData data,
                out _,
                out _);

            GameObject vfxGo = CreateObject("SoulShotVfxSpawner");
            VfxSpawner vfxSpawner = vfxGo.AddComponent<VfxSpawner>();
            Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            _created.Add(tex);
            Sprite sp = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 32f);
            _created.Add(sp);
            VfxDefinition homingVfx = VfxDefinition.Create("TestHomingMuzzle", new[] { sp }, fps: 24f, scale: 1f, sortingOrder: 15, prewarmCount: 2);
            _created.Add(homingVfx);

            var soData = new UnityEditor.SerializedObject(data);
            soData.FindProperty("_vfx").FindPropertyRelative("_homingSoulVfx").objectReferenceValue = homingVfx;
            soData.ApplyModifiedPropertiesWithoutUndo();
            boss.Context.Vfx = vfxSpawner;

            boss.BeginCombat();
            boss.SetStageForTests(1, clearForcedAction: true);
            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.SoulShot));

            StepUntil(() => boss.SoulShotState.ShotsFiredThisCast >= 1, boss, maxSteps: 120, dt: 0.05f);
            Assert.GreaterOrEqual(boss.SoulShotState.ShotsFiredThisCast, 1);
            Assert.AreEqual(-1, boss.Context.Motor.FacingDirection, "Boss must face left toward Player at x=-6.");
            Assert.IsFalse(boss.SoulShotState.LastMuzzleVfxFlipX,
                "DeathSoulShotState must pass flipX=false when rotating by ~180 deg fan angle so muzzle VFX never double-flips backward (VFX-11).");
            Assert.Greater(boss.SoulShotState.LastMuzzleVfxAngleDeg, 90f);
            Assert.Less(boss.SoulShotState.LastMuzzleVfxAngleDeg, 270f);
        }

        [Test]
        public void DeathSoulUltimateState_AppliesSlowMo0Point25sAt0Point1Scale_AndFadesArenaFloorMist()
        {
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(-3f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");
            DeathBossController boss = CreateBoss(
                player: player.Controller,
                bossPos: new Vector2(2f, 3.5f),
                out _,
                out _,
                out _);

            GameObject hitStopGo = CreateObject("UltiSlowMoHitStop");
            HitStop hitStop = hitStopGo.AddComponent<HitStop>();
            boss.Context.HitStop = hitStop;

            GameObject mistGo = CreateObject("Mist_ArenaFloor");
            SpriteRenderer mistSr = mistGo.AddComponent<SpriteRenderer>();
            mistSr.color = new Color(0.84f, 0.94f, 1.0f, 0.72f);
            boss.Context.ArenaFloorMist = mistSr;

            GameObject backdropGo = CreateObject("UltiBackdropSlowTest");
            SpriteRenderer backdropSr = backdropGo.AddComponent<SpriteRenderer>();
            backdropSr.color = new Color(0.03f, 0.02f, 0.07f, 0f);
            backdropSr.enabled = false;
            boss.Context.UltiDarknessBackdrop = backdropSr;

            boss.BeginCombat();
            boss.SetStageForTests(3, clearForcedAction: true);
            boss.Context.Souls.StealSoul(6, boss.Context.HeroHeadPosition, boss.Context.CenterPosition);
            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.SoulUltimate));

            StepUntil(() => boss.SoulUltimateState.HasGrabbedPlayer, boss, maxSteps: 200, dt: 0.05f);
            for (int i = 0; i < 20; i++)
            {
                boss.Tick(0.05f);
                boss.FixedTick(0.05f);
            }

            Assert.Less(mistSr.color.a, 0.72f,
                "ArenaFloorMist must fade out cleanly in sync with UltiDarkness during SoulUltimate drain.");

            StepUntil(() => boss.SoulUltimateState.Detonated, boss, maxSteps: 220, dt: 0.05f);
            Assert.IsTrue(boss.SoulUltimateState.Detonated);
            Assert.AreEqual(0.1f, Time.timeScale, 1e-3f,
                "SoulUltimate detonation must call HitStop.Slow(0.25f, 0.1f) -> Time.timeScale == 0.1f, NOT swapped 0.25f (VFX-16).");

            System.Reflection.FieldInfo slowUntilField = typeof(HitStop).GetField(
                "_slowUntil",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(slowUntilField);
            float remainingSlow = (float)slowUntilField.GetValue(hitStop) - Time.unscaledTime;
            Assert.GreaterOrEqual(remainingSlow, 0.20f,
                $"SoulUltimate slow-mo duration must be ~0.25s (not swapped 0.10s), measured remaining={remainingSlow:F3}s.");
            Assert.AreEqual(0.72f, mistSr.color.a, 1e-3f,
                "ArenaFloorMist alpha must restore cleanly to base alpha after SoulUltimate detonation.");
        }

        [Test]
        public void SetBossCorpseOnGround_KeepsSortingOrderAboveGrass_AndZeroRotation_WhilePreservingPhase2Hook()
        {
            BossDeathData data = ScriptableObject.CreateInstance<BossDeathData>();
            _created.Add(data);

            GameObject boundsGo = CreateObject("ArenaBoundsCorpse");
            DeathArenaBounds bounds = boundsGo.AddComponent<DeathArenaBounds>();
            bounds.ConfigureFallbackBounds(-12.75f, 12.75f, 0f, 15f);

            GameObject bossGo = CreateObject("BossDeathCorpse");
            bossGo.transform.position = new Vector3(1f, 4.0f, 0f);
            bossGo.AddComponent<Health>();

            GameObject visualGo = new GameObject("Visual");
            visualGo.transform.SetParent(bossGo.transform, false);
            visualGo.transform.localPosition = new Vector3(0f, -2.0625f, 0f);
            SpriteRenderer visualSr = visualGo.AddComponent<SpriteRenderer>();
            visualSr.sortingLayerName = "Actors";
            visualSr.sortingOrder = 10;

            DeathBossController boss = bossGo.AddComponent<DeathBossController>();
            boss.AutoStepInUnityLifecycle = false;
            BossDeathPlayerTestHarness.SetPrivateField(boss, "_visualRenderer", visualSr);
            boss.InitializeForTests(data, bounds, player: null);

            Assert.AreSame(visualSr, boss.Context.Animator.SpriteRenderer,
                "InitializeForTests must bind _visualRenderer onto DeathAnimatorBridge.");
            boss.Context.Animator.PlayState("death_loop");

            boss.Context.SetBossCorpseOnGround(true, bounds.FloorY);

            Assert.IsTrue(boss.Context.IsBossCorpseOnGround, "Phase 2 hook IsBossCorpseOnGround must be true.");
            Assert.AreEqual(bounds.FloorY + 0.55f, bossGo.transform.position.y, 0.05f,
                "Fallen corpse root Y must preserve FloorY + 0.55f contract.");
            Assert.AreEqual("death_loop", boss.Context.Animator.CurrentClipName,
                "Fallen corpse must preserve death_loop clip contract.");
            Assert.GreaterOrEqual(visualSr.sortingOrder, 10,
                "Corpse SpriteRenderer sortingOrder must stay >= 10 (strictly above floor grass/foliage, VFX-07).");
            Assert.AreEqual(0f, Quaternion.Angle(Quaternion.identity, visualGo.transform.localRotation), 1e-3f,
                "Corpse Visual localRotation must stay Quaternion.identity (zero rigid -82 deg tilt hack, VFX-07).");
        }

        [Test]
        public void BigScytheSweep_Stage2SoloDown_PreservesDangerColumnAfterNormalFinish_WhileAbortReleasesIt()
        {
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(6f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");
            DeathBossController boss = CreateBoss(
                player: player.Controller,
                bossPos: new Vector2(0f, 3.5f),
                out BossDeathData data,
                out _,
                out _);

            GameObject vfxGo = CreateObject("Stage2ColumnVfxSpawner");
            VfxSpawner vfxSpawner = vfxGo.AddComponent<VfxSpawner>();
            Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            _created.Add(tex);
            Sprite sp = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 32f);
            _created.Add(sp);

            // Long-lived clip in EditMode (fps=1f, 3 frames) so only explicit StopAndRelease() can deactivate it
            VfxDefinition loopDef = VfxDefinition.Create("Stage2Loop", new[] { sp }, fps: 1f, scale: 1f, sortingOrder: 5, prewarmCount: 3);
            VfxDefinition gradDef = VfxDefinition.Create("Stage2Grad", new[] { sp, sp, sp }, fps: 1f, scale: 1f, sortingOrder: 4, prewarmCount: 3);
            VfxDefinition beamDef = VfxDefinition.Create("Stage2Beam", new[] { sp, sp, sp }, fps: 1f, scale: 1f, sortingOrder: 6, prewarmCount: 3);
            _created.Add(loopDef);
            _created.Add(gradDef);
            _created.Add(beamDef);

            var soData = new UnityEditor.SerializedObject(data);
            UnityEditor.SerializedProperty vfxProp = soData.FindProperty("_vfx");
            vfxProp.FindPropertyRelative("_bigScythePreshotLoopVfx").objectReferenceValue = loopDef;
            vfxProp.FindPropertyRelative("_bigScythePreshotGradientVfx").objectReferenceValue = gradDef;
            vfxProp.FindPropertyRelative("_bigScythePreshotBeamVfx").objectReferenceValue = beamDef;
            soData.ApplyModifiedPropertiesWithoutUndo();
            boss.Context.Vfx = vfxSpawner;

            // 1. Stage 2 solo BigScytheAtkDown: normal FinishSweep() must NOT kill vertical danger column on Frame 0 (P0-1)
            boss.BeginCombat();
            boss.SetStageForTests(2, clearForcedAction: true);
            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.BigScytheAttack));
            StepUntil(() => boss.BigScytheSweepState.ExecutedDownSweep, boss, maxSteps: 160, dt: 0.05f);
            Assert.IsTrue(boss.BigScytheSweepState.ExecutedDownSweep);

            PooledVfx soloGradColumn = boss.BigScytheSweepState.ActiveWarningBeamVfx[0];
            if (soloGradColumn == null)
            {
                PooledVfx[] pooled = vfxSpawner.GetComponentsInChildren<PooledVfx>(true);
                for (int i = 0; i < pooled.Length; i++)
                {
                    if (pooled[i] != null && pooled[i].Definition == gradDef && pooled[i].gameObject.activeSelf)
                    {
                        soloGradColumn = pooled[i];
                        break;
                    }
                }
            }

            Assert.IsNotNull(soloGradColumn, "Stage 2 ExecuteDownSweep must leave an active vertical danger column VFX.");
            Assert.IsTrue(soloGradColumn.gameObject.activeSelf, "Danger column must stay active on ExecuteDownSweep.");

            StepUntil(() => !(boss.ActiveState is DeathBigScytheSweepState), boss, maxSteps: 160, dt: 0.05f);
            Assert.IsInstanceOf<DeathActionSelectState>(boss.ActiveState);
            Assert.AreEqual("fauchageDown_deleteSythe", boss.BigScytheSweepState.LastDeleteClipName);
            Assert.IsTrue(soloGradColumn.gameObject.activeSelf,
                "Normal Stage 2 FinishSweep() exit must let the vertical danger column play out instead of killing it on Frame 0 (P0-1).");

            // 2. Negative control: AbortAndCleanup() / stun interrupt MUST still release active danger column immediately
            vfxSpawner.ReleaseAllActive();
            boss.Context.ResetAllCooldowns();
            boss.Context.ClearAiLock();
            boss.SetStageForTests(3, clearForcedAction: true);
            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.BigScytheAttack));
            StepUntil(() => boss.BigScytheSweepState.ExecutedDownSweep, boss, maxSteps: 160, dt: 0.05f);

            PooledVfx abortGradColumn = boss.BigScytheSweepState.ActiveWarningBeamVfx[0];
            Assert.IsNotNull(abortGradColumn);
            Assert.IsTrue(abortGradColumn.gameObject.activeSelf);

            boss.AbortAndCleanup();
            Assert.IsFalse(abortGradColumn.gameObject.activeSelf,
                "AbortAndCleanup() / interrupt must immediately release active danger column VFX.");
        }

        [Test]
        public void PooledVfx_PlaybackToken_StaleStopAndReleaseIsNoOpAfterPoolReuse()
        {
            GameObject vfxGo = CreateObject("TokenVfxSpawner");
            VfxSpawner spawner = vfxGo.AddComponent<VfxSpawner>();
            Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            _created.Add(tex);
            Sprite sp = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 32f);
            _created.Add(sp);
            VfxDefinition def = VfxDefinition.Create("TokenTestVfx", new[] { sp, sp }, fps: 12f, scale: 1f, sortingOrder: 5, prewarmCount: 1);
            _created.Add(def);

            PooledVfx first = spawner.PlayHandle(def, Vector2.zero);
            Assert.IsNotNull(first);
            uint oldToken = first.PlaybackToken;
            Assert.AreNotEqual(0u, oldToken, "Active PooledVfx must carry a non-zero PlaybackToken.");
            Assert.IsTrue(first.IsPlayingToken(oldToken));

            first.StopAndRelease(oldToken);
            Assert.IsFalse(first.IsPlaying);
            Assert.IsFalse(first.IsPlayingToken(oldToken));

            // Re-pop the exact same pooled instance -> new monotonic token must reject stale StopAndRelease(oldToken)
            PooledVfx reused = spawner.PlayHandle(def, new Vector2(3f, 1f));
            Assert.AreSame(first, reused, "Pool of size 1 must return the same PooledVfx instance on reuse.");
            uint newToken = reused.PlaybackToken;
            Assert.AreNotEqual(oldToken, newToken, "Reused PooledVfx must increment PlaybackToken.");
            Assert.IsTrue(reused.IsPlayingToken(newToken));
            Assert.IsFalse(reused.IsPlayingToken(oldToken));

            first.StopAndRelease(oldToken);
            Assert.IsTrue(reused.IsPlaying && reused.gameObject.activeSelf,
                "Stale handle StopAndRelease(oldToken) must be a safe no-op after pool reuse (P1-4).");

            reused.StopAndRelease(newToken);
            Assert.IsFalse(reused.IsPlaying);
            Assert.IsFalse(reused.gameObject.activeSelf);

            // ReleaseAllActive must cleanly stop every active pooled VFX without leaving bleed
            PooledVfx a = spawner.PlayHandle(def, Vector2.left);
            PooledVfx b = spawner.PlayHandle(def, Vector2.right);
            Assert.IsTrue(a.IsPlaying && b.IsPlaying);
            spawner.ReleaseAllActive();
            Assert.IsFalse(a.IsPlaying || a.gameObject.activeSelf);
            Assert.IsFalse(b.IsPlaying || b.gameObject.activeSelf);
        }

        private DeathBossController CreateBoss(
            PlayerController player,
            Vector2 bossPos,
            out BossDeathData data,
            out DeathArenaBounds bounds,
            out GameObject bossGo)
        {
            data = ScriptableObject.CreateInstance<BossDeathData>();
            _created.Add(data);

            GameObject boundsGo = CreateObject("ArenaBounds");
            bounds = boundsGo.AddComponent<DeathArenaBounds>();
            bounds.ConfigureFallbackBounds(-12.75f, 12.75f, 0f, 15f);

            bossGo = CreateObject("BossDeath");
            bossGo.transform.position = new Vector3(bossPos.x, bossPos.y, 0f);
            bossGo.AddComponent<Health>();

            DeathBossController boss = bossGo.AddComponent<DeathBossController>();
            boss.AutoStepInUnityLifecycle = false;
            boss.RandomRange = (min, max) => (min + max) * 0.5f;
            boss.InitializeForTests(data, bounds, player);
            return boss;
        }

        private static void StepUntil(Func<bool> predicate, DeathBossController boss, int maxSteps, float dt)
        {
            for (int i = 0; i < maxSteps; i++)
            {
                if (predicate())
                {
                    return;
                }

                boss.Tick(dt);
                boss.FixedTick(dt);
            }
        }

        private GameObject CreateObject(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform);
            _created.Add(go);
            return go;
        }
    }
}
