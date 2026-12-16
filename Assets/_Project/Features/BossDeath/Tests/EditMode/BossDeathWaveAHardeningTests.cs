using System;
using System.Collections.Generic;
using System.Threading;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.RunFlow;
using DeadCells.VFX;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace DeadCells.BossDeath.Tests
{
    public sealed class BossDeathWaveAHardeningTests
    {
        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();
        private GameObject _root;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("__BossDeathWaveAHardeningTests");
            _created.Add(_root);
            Time.timeScale = 1f;
            BossScreenFlashOverlay.ReducedFlashScale = 1f;
            DarkFantasyHud.SetVisible(true);
            MinimapHud.SetSequenceBlocked(false);
        }

        [TearDown]
        public void TearDown()
        {
            BossDamagePopup.ClearPoolForTests();
            BossScreenFlashOverlay.ReducedFlashScale = 1f;
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_created[i]);
                }
            }

            _created.Clear();
            Time.timeScale = 1f;
            DarkFantasyHud.SetVisible(true);
            MinimapHud.SetSequenceBlocked(false);
        }

        [Test]
        public void P0_1_LethalBossAttackViaEncounterController_KeepsBossDormantAndPreventsResurrection()
        {
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(1f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");
            // Drop player to 50 HP so SoulUltimate's 90% MaxHP nuke (90 dmg) kills Player synchronously inside Detonate().
            player.Health.RestoreLivingHealth(100, 50);

            DeathBossController boss = CreateBoss(player.Controller, new Vector2(4f, 3.5f), out BossDeathData data, out DeathArenaBounds bounds, out _);

            GameObject encGo = CreateObject("Encounter_P0_1");
            BossEncounterController encounter = encGo.AddComponent<BossEncounterController>();
            encounter.Configure(
                runSession: null,
                player: player.Controller,
                bounds: bounds,
                data: data,
                playerInput: player.Input);
            encounter.SetPhases(new IBossPhase[] { boss });
            encounter.StartEncounter();

            boss.SetStageForTests(3, clearForcedAction: true);
            boss.Context.Souls.StealSoul(6, boss.Context.HeroHeadPosition, boss.Context.CenterPosition);

            int actionsAfterDeath = 0;
            bool playerDied = false;
            player.Health.Died += _ => playerDied = true;
            boss.ActionSelected += _ =>
            {
                if (playerDied)
                {
                    actionsAfterDeath++;
                }
            };

            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.SoulUltimate));
            StepUntil(() => playerDied, boss, maxSteps: 600, dt: 0.05f);

            Assert.IsTrue(playerDied, "SoulUltimate detonation must kill the 50 HP Player synchronously.");
            Assert.IsFalse(boss.IsCombatActive, "BossEncounterController.OnPlayerDied -> AbortAndCleanup must deactivate combat.");
            Assert.IsInstanceOf<DeathDormantState>(boss.ActiveState,
                "CompleteCurrentAction after synchronous Player death MUST NOT resurrect Boss into DeathActionSelectState.");

            // Stepping Tick/FixedTick repeatedly after Player death must never dispatch new actions or leave DormantState.
            for (int i = 0; i < 60; i++)
            {
                boss.Tick(0.05f);
                boss.FixedTick(0.05f);
            }

            Assert.IsInstanceOf<DeathDormantState>(boss.ActiveState);
            Assert.AreEqual(0, actionsAfterDeath, "Dormant boss must never select combat actions after Player death.");
        }

        [Test]
        public void P0_2_ChainHonorsPlayerIFramesAndGrace_AndTimeoutAbortResetsSoulsWithCooldown()
        {
            // Part A: Rolling invulnerability and post-cutscene grace allow Player to dodge through SoulUltimate chains.
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(5f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");

            GameObject chainGo = CreateObject("RollDodgeChain");
            DeathChainEntity chain = chainGo.AddComponent<DeathChainEntity>();
            chain.AutoTickInUnityLifecycle = false;
            chain.HonorTargetInvulnerability = true;

            int grabs = 0;
            chain.Initialize(Vector2.zero, player.PlayerGo.transform, DeathChainEntity.DefaultGrabRadiusUnits, (_, _) => grabs++);

            // Player enters roll i-frames before chain crosses target X=5.0
            player.Context.IsInvulnerable = true;
            for (int i = 0; i < 12; i++)
            {
                chain.Tick(0.05f); // moves ~9.45u right past X=5.0
            }

            Assert.IsFalse(chain.HasGrabbed, "Chain must NOT grab Player while PlayerContext.IsInvulnerable is true.");
            Assert.AreEqual(0, grabs);
            Assert.Greater(chain.TipPosition.x, 5.75f, "Chain must pass cleanly past rolling Player instead of snapping onto them.");

            // Post-cutscene grace also prevents immediate grab
            player.Context.IsInvulnerable = false;
            player.Controller.GrantBriefInvulnerability(0.5f);
            Assert.IsTrue(player.Controller.IsPostCutsceneGraceActive);

            GameObject graceChainGo = CreateObject("GraceDodgeChain");
            DeathChainEntity graceChain = graceChainGo.AddComponent<DeathChainEntity>();
            graceChain.AutoTickInUnityLifecycle = false;
            graceChain.HonorTargetInvulnerability = true;
            graceChain.Initialize(new Vector2(3.5f, 0f), player.PlayerGo.transform, DeathChainEntity.DefaultGrabRadiusUnits, (_, _) => grabs++);
            for (int i = 0; i < 8; i++)
            {
                graceChain.Tick(0.05f);
            }

            Assert.IsFalse(graceChain.HasGrabbed, "Chain must honor PlayerController.IsPostCutsceneGraceActive.");
            Assert.AreEqual(0, grabs);

            // Part B: Timeout abort clears stolen souls AND starts SoulUltimate cooldown (killing infinite 0.5s retry loop).
            BossDeathPlayerTestHarness farPlayer = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(500f, 0f));
            DeathBossController boss = CreateBoss(farPlayer.Controller, new Vector2(0f, 3.5f), out BossDeathData data, out _, out _);
            float now = 10f;
            boss.Clock = () => now;
            boss.BeginCombat();
            boss.SetStageForTests(3, clearForcedAction: true);
            boss.Context.Souls.StealSoul(6, boss.Context.HeroHeadPosition, boss.Context.CenterPosition);

            Assert.GreaterOrEqual(data.SoulUltimate.CooldownSeconds, 8f, "SoulUltimate default cooldown must be non-zero.");
            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.SoulUltimate));

            for (int i = 0; i < 125; i++)
            {
                now += 0.05f;
                boss.Tick(0.05f);
            }

            Assert.IsTrue(boss.SoulUltimateState.AbortedByTimeout);
            Assert.AreEqual(0, boss.Context.Souls.SoulLevel, "Timeout abort must consume/clear stolen souls.");
            Assert.IsFalse(boss.Context.IsSkillReady(DeathSkillId.SoulUltimate), "Timeout abort must place SoulUltimate on cooldown.");

            // Step 1.0s past 0.5s AbortAiLockSeconds: Boss MUST NOT re-enter SoulUltimate!
            for (int i = 0; i < 20; i++)
            {
                now += 0.05f;
                boss.Tick(0.05f);
            }

            Assert.AreNotEqual(DeathAction.SoulUltimate, boss.CurrentAction,
                "Boss must NEVER enter an infinite 0.5s SoulUltimate retry loop after timeout abort.");
        }

        [Test]
        public void P1_1_BigScytheSweep_ReFaceAt27Point5Percent_SyncsWarningPillarVfxToNewSide()
        {
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(6f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");

            DeathBossController boss = CreateBoss(player.Controller, new Vector2(0f, 3.5f), out BossDeathData data, out _, out _);

            GameObject vfxGo = CreateObject("TestVfxSpawner");
            VfxSpawner vfxSpawner = vfxGo.AddComponent<VfxSpawner>();
            Texture2D tex = Track(new Texture2D(2, 2, TextureFormat.RGBA32, false));
            Sprite sp = Track(Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 32f));
            VfxDefinition preshotLoop = Track(VfxDefinition.Create("TestBigScythePreshotLoop", new[] { sp }, fps: 1f, scale: 1f, sortingOrder: 5, prewarmCount: 3));
            data.Vfx.SetEditorDefinitions(
                null, null, null, null,
                bigScythePreshotLoopVfx: preshotLoop,
                null, null, null, null, null, null, null, null, null);
            boss.Context.Vfx = vfxSpawner;

            boss.BeginCombat();
            boss.SetStageForTests(2, clearForcedAction: true);

            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.BigScytheAttack));
            StepUntil(() => boss.BigScytheSweepState.CurrentSubPhase == DeathBigScytheSweepState.SubPhase.ChargeDown, boss, maxSteps: 120, dt: 0.05f);

            Assert.AreEqual(1, boss.Context.Motor.FacingDirection, "Boss should initially face right toward Player at x=+6.");
            float bossX = boss.Context.CenterPosition.x;
            for (int i = 0; i < 3; i++)
            {
                PooledVfx vfxHandle = boss.BigScytheSweepState.ActiveWarningPillarVfx[i];
                Assert.IsNotNull(vfxHandle, $"Warning pillar VFX #{i} must be tracked.");
                Assert.Greater(vfxHandle.transform.position.x, bossX, "Initial warning pillar VFX must sit on Boss's right side.");
            }

            // Player crosses behind Boss to the left BEFORE the 27.5% re-face beat
            player.PlayerGo.transform.position = new Vector3(bossX - 5.0f, 0f, 0f);
            for (int i = 0; i < 12; i++)
            {
                boss.Tick(0.05f); // 0.60s >= 0.55s (27.5% of 2.0s charge)
            }

            Assert.AreEqual(-1, boss.Context.Motor.FacingDirection, "Boss must flip facing left at ReFaceChargeRatio.");
            Assert.AreEqual(1, boss.BigScytheSweepState.WarningPillarResyncCount);
            for (int i = 0; i < 3; i++)
            {
                Vector2 expectedPos = boss.BigScytheSweepState.WarningPillarPositions[i];
                PooledVfx vfxHandle = boss.BigScytheSweepState.ActiveWarningPillarVfx[i];
                Assert.IsNotNull(vfxHandle);
                Assert.Less(expectedPos.x, bossX, "Updated warning pillar position must sit on Boss's left side.");
                Assert.AreEqual(expectedPos.x, vfxHandle.transform.position.x, 1e-3f,
                    "Active warning pillar VFX must move immediately to the new flipped facing side.");
                Assert.IsTrue(vfxHandle.GetComponent<SpriteRenderer>().flipX,
                    "Active warning pillar VFX SpriteRenderer.flipX must match facing=-1.");
            }
        }

        [Test]
        public void P1_4_MultiThresholdCollapsesIntoOneScream_AppliesScreamDamageReduction_AndBlocksBackToBackSoulBlastSpam()
        {
            DeathBossController boss = CreateBoss(player: null, new Vector2(0f, 3.5f), out _, out _, out GameObject bossGo);
            boss.BeginCombat();

            // 1. Burst from 1000 HP straight to 250 HP (crosses 80%, 60%, and 30% in 1 hit) -> collapses to Stage 3 in ONE scream!
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(750, 1, 0f, 0f, true, bossGo)));
            Assert.AreEqual(250, boss.Health.Current);
            Assert.AreEqual(3, boss.CurrentStage, "Multi-threshold burst must jump directly to Stage 3.");
            Assert.AreEqual(DeathAction.ScytheCombo, boss.ForcedAction, "ForcedAction must match the highest crossed stage.");
            Assert.IsInstanceOf<DeathStageScreamState>(boss.ActiveState);

            // 2. Non-lethal hit DURING StageScream receives 35% damage reduction (100 -> 65 damage taken: 250 -> 185 HP)
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(100, 1, 0f, 0f, false, bossGo)));
            Assert.AreEqual(185, boss.Health.Current, "StageScream must apply 35% damage reduction to non-lethal hits.");

            // Finish the single 1.1s scream -> transitions cleanly into ActionSelectState with ZERO extra screams!
            boss.Tick(1.15f);
            Assert.IsInstanceOf<DeathActionSelectState>(boss.ActiveState);
            boss.Tick(0.05f);
            Assert.IsNotInstanceOf<DeathStageScreamState>(boss.ActiveState,
                "Boss must NOT chain into a 2nd or 3rd stationary scream after multi-threshold collapse.");

            // 3. Anti-repeat penalty prevents SoulBlast from spamming back-to-back when other skills are ready
            boss.SetStageForTests(3, clearForcedAction: true);
            boss.Context.ResetAllCooldowns();
            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.SoulBlast));
            boss.CompleteCurrentAction();
            boss.Context.ResetAllCooldowns(); // simulate short SoulBlast cooldown ready again

            for (int r = 0; r < 12; r++)
            {
                int captured = r;
                DeathAction next = boss.ChooseNextAction(distanceToHero: 3.0f, randomInt: _ => captured);
                Assert.AreNotEqual(DeathAction.SoulBlast, next,
                    "Anti-repeat must prevent back-to-back SoulBlast selection when other ready actions exist.");
            }

            // When SoulBlast is the ONLY ready skill, it remains selectable (no AI stall)
            boss.Context.PutSkillOnCooldown(DeathSkillId.ScytheCombo, 10f);
            boss.Context.PutSkillOnCooldown(DeathSkillId.ScytheThrow, 10f);
            boss.Context.PutSkillOnCooldown(DeathSkillId.BigScytheAtkDown, 10f);
            boss.Context.PutSkillOnCooldown(DeathSkillId.SoulShot, 10f);
            Assert.AreEqual(DeathAction.SoulBlast, boss.ChooseNextAction(distanceToHero: 3.0f, randomInt: _ => 0));
        }

        [Test]
        public void P1_2_And_P1_3_SubEntityPoolingReusesInstances_CircleDamageHasZeroPhantomFallback_AndFlashScaleApplies()
        {
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(0f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");
            DeathBossController boss = CreateBoss(player.Controller, new Vector2(6f, 3.5f), out _, out _, out _);
            boss.BeginCombat();

            // 1. Chain, HomingSoul, Sickle, and SoulOrb return cleanly to DeathContext pools and reuse instances
            DeathChainEntity chain1 = boss.Context.SpawnChain(Vector2.zero, player.PlayerGo.transform, 0.75f, null);
            chain1.DisposeChain();
            Assert.AreEqual(1, boss.Context.PooledChainCount);
            DeathChainEntity chain2 = boss.Context.SpawnChain(Vector2.zero, player.PlayerGo.transform, 0.75f, null);
            Assert.AreSame(chain1, chain2, "SpawnChain must reuse pooled DeathChainEntity without re-instantiating.");
            chain2.DisposeChain();

            HomingSoulProjectile proj1 = boss.Context.SpawnHomingSoul(new Vector2(6f, 3.5f), 0f, 9f, 0.05f, 10, null);
            proj1.Tick(0.1f); // expires -> returns to pool
            Assert.AreEqual(1, boss.Context.PooledHomingSoulCount);
            HomingSoulProjectile proj2 = boss.Context.SpawnHomingSoul(new Vector2(6f, 3.5f), 0f, 9f, 1.0f, 10, null);
            Assert.AreSame(proj1, proj2, "SpawnHomingSoul must reuse pooled HomingSoulProjectile.");
            proj2.ReturnToPool();

            DeathSickleEntity sickle1 = boss.Context.SpawnSickle(new Vector2(4f, 2f));
            sickle1.ReturnToPool();
            Assert.AreEqual(1, boss.Context.PooledSickleCount);
            DeathSickleEntity sickle2 = boss.Context.SpawnSickle(new Vector2(4f, 2f));
            Assert.AreSame(sickle1, sickle2, "SpawnSickle must reuse pooled DeathSickleEntity.");
            sickle2.ReturnToPool();

            boss.Context.Souls.StealSoul(2, boss.Context.HeroHeadPosition, boss.Context.CenterPosition);
            ISoulOrbVisual firstOrb = boss.Context.Souls.ActiveOrbs[0];
            boss.Context.Souls.ClearAll();
            Assert.AreEqual(2, boss.Context.PooledSoulOrbCount);
            boss.Context.Souls.StealSoul(2, boss.Context.HeroHeadPosition, boss.Context.CenterPosition);
            Assert.IsTrue(
                ReferenceEquals(firstOrb, boss.Context.Souls.ActiveOrbs[0]) ||
                ReferenceEquals(firstOrb, boss.Context.Souls.ActiveOrbs[1]),
                "SpawnSoulOrb must reuse pooled SoulOrbEntity instances.");
            boss.Context.Souls.ClearAll();

            // 2. Circle damage removes inflated +0.45f fallback outside Player BoxCollider2D bounds
            BoxCollider2D playerBox = player.Collider;
            float playerHalfW = playerBox != null ? (playerBox.size.x * 0.5f + playerBox.edgeRadius) : 0.4f;
            Vector2 playerBoxCenter = playerBox != null ? (Vector2)player.PlayerGo.transform.position + playerBox.offset : boss.Context.HeroCenterPosition;
            float testRadius = 2.0f;
            // Place circle 0.25u clear of player's collider edge (would have hit under legacy +0.45f fallback!)
            Vector2 outsideCenter = new Vector2(playerBoxCenter.x + playerHalfW + testRadius + 0.25f, playerBoxCenter.y);
            Physics2D.SyncTransforms();
            Assert.IsFalse(boss.Context.TryDealCircleDamage(outsideCenter, testRadius, 20, 0f),
                "TryDealCircleDamage must NOT deal phantom damage outside radius (no +0.45f inflation).");
            Assert.AreEqual(100, player.Health.Current);

            // 3. BossScreenFlashOverlay.ReducedFlashScale scales pulse peak alpha cleanly
            GameObject flashGo = CreateObject("FlashScaleTest");
            BossScreenFlashOverlay flash = flashGo.AddComponent<BossScreenFlashOverlay>();
            flash.Configure(flashGo.AddComponent<Image>(), flashGo.AddComponent<CanvasGroup>());
            float now = 1f;
            flash.SetClock(() => now);
            BossScreenFlashOverlay.ReducedFlashScale = 0.25f;
            Assert.IsTrue(flash.TryPulse(Color.white, 0.2f, 0.8f));
            Assert.AreEqual(0.2f, flash.CurrentAlpha, 1e-4f, "ReducedFlashScale=0.25 must scale 0.8 alpha down to 0.2.");
        }

        [Test]
        public void BossAudioHardening_SingleChainLoop_SingleWallClose_PersistentEntitySfx_MusicFadeBeforeDefeat_AndHitImpactCooldown()
        {
            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(_root.transform, new Vector2(1f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");
            DeathBossController boss = CreateBoss(player.Controller, new Vector2(5f, 3.5f), out BossDeathData data, out DeathArenaBounds bounds, out GameObject bossGo);

            AudioClip loopChainClip = Track(AudioClip.Create("LoopChain", 1024, 1, 44100, false));
            AudioClip wallCloseClip = Track(AudioClip.Create("WallClose", 1024, 1, 44100, false));
            AudioClip introMusic = Track(AudioClip.Create("IntroMusic", 4410, 1, 44100, false));
            AudioClip loopMusic = Track(AudioClip.Create("LoopMusic", 4410, 1, 44100, false));
            AudioClip ambMusic = Track(AudioClip.Create("AmbMusic", 4410, 1, 44100, false));
            AudioClip breakClip = Track(AudioClip.Create("SickleBreak", 1024, 1, 44100, false));
            AudioClip hitClip = Track(AudioClip.Create("SoulHit", 1024, 1, 44100, false));
            data.Audio.SetEditorClips(
                null, null, breakClip, null, wallCloseClip, loopChainClip, null,
                null, null, null, null, null, introMusic, loopMusic, ambMusic);

            // 1. P0-8: SoulUltimate spawns 4 chains where ONLY chain[0] enables PlayLoopSfx (no 5x overlapping loops / PlayOneShot leak)
            boss.BeginCombat();
            boss.SetStageForTests(3, clearForcedAction: true);
            boss.Context.Souls.StealSoul(6, boss.Context.HeroHeadPosition, boss.Context.CenterPosition);
            Assert.IsTrue(boss.TryDispatchActionState(DeathAction.SoulUltimate));
            Assert.AreEqual(4, boss.SoulUltimateState.ActiveChains.Count);
            Assert.IsTrue(boss.SoulUltimateState.ActiveChains[0].PlayLoopSfx, "Only chain index 0 may play ChainLoopSfx.");
            for (int i = 1; i < 4; i++)
            {
                Assert.IsFalse(boss.SoulUltimateState.ActiveChains[i].PlayLoopSfx,
                    $"Chain index {i} must disable PlayLoopSfx to stay strictly at 1 stoppable loop.");
            }

            boss.AbortAndCleanup();

            // 2. P0-7: Persistent SFX callback fires on Sickle death and HomingSoul hit before pool return / destroy
            AudioClip capturedSickleClip = null;
            DeathSickleEntity sickle = CreateObject("SickleSfxTest").AddComponent<DeathSickleEntity>();
            sickle.AutoTickInUnityLifecycle = false;
            sickle.DestroyGameObjectOnDeath = false;
            sickle.Initialize(Vector2.zero, player.PlayerGo.transform, 4.5f, 10, 1 << 7,
                breakSfx: breakClip, playSfx: c => capturedSickleClip = c);
            sickle.Tick(1.05f); // complete fade-in
            Assert.IsTrue(sickle.Health.TakeDamage(new DamageInfo(5, 1, 0f, 0f, false, player.PlayerGo)));
            Assert.AreSame(breakClip, capturedSickleClip, "Sickle break SFX must dispatch through persistent callback.");

            AudioClip capturedHomingClip = null;
            Physics2D.SyncTransforms();
            HomingSoulProjectile proj = CreateObject("HomingSfxTest").AddComponent<HomingSoulProjectile>();
            proj.AutoTickInUnityLifecycle = false;
            proj.DestroyGameObjectOnFinish = false;
            Vector2 playerCenter = (Vector2)player.PlayerGo.transform.position + player.Collider.offset;
            proj.Initialize(playerCenter, 0f, 9f, 2f, 5, player.PlayerGo.transform, 1 << 7,
                hitSfx: hitClip, playSfx: c => capturedHomingClip = c);
            proj.Tick(0.02f);
            Assert.AreSame(hitClip, capturedHomingClip, "HomingSoul hit SFX must dispatch through persistent callback.");

            // 3. P0-9: EnterRoomDeathBossSequence suppresses per-wall SFX so WallCloseSfx plays strictly ONCE centrally
            DeathArenaWall leftWall = CreateObject("LeftWallSfx").AddComponent<DeathArenaWall>();
            leftWall.Configure(leftWall.gameObject.AddComponent<BoxCollider2D>(), closeSfx: wallCloseClip, audioSource: leftWall.gameObject.AddComponent<AudioSource>());
            DeathArenaWall rightWall = CreateObject("RightWallSfx").AddComponent<DeathArenaWall>();
            rightWall.Configure(rightWall.gameObject.AddComponent<BoxCollider2D>(), closeSfx: wallCloseClip, audioSource: rightWall.gameObject.AddComponent<AudioSource>());
            AudioSource encSfx = CreateObject("EncSfx").AddComponent<AudioSource>();

            var seq = new EnterRoomDeathBossSequence();
            var seqSettings = new EnterRoomDeathBossSequence.Settings
            {
                LeftArenaWall = leftWall,
                RightArenaWall = rightWall,
                SfxSource = encSfx,
                WallCloseSfx = wallCloseClip,
                WaitUnscaled = (_, ct) => BossUnscaledWait.Completed(),
                UnscaledDeltaTimeProvider = () => 0.1f
            };
            Awaitable<bool> introRun = seq.RunAsync(seqSettings, CancellationToken.None);
            Assert.IsTrue(introRun.GetAwaiter().IsCompleted);
            Assert.AreEqual(0, leftWall.CloseSfxPlayCount, "LeftArenaWall per-wall SFX must be suppressed during synced intro slam.");
            Assert.AreEqual(0, rightWall.CloseSfxPlayCount, "RightArenaWall per-wall SFX must be suppressed during synced intro slam.");
            Assert.AreEqual(1, seq.WallCloseSfxPlayCount, "Central WallCloseSfx must fire strictly once.");

            // 4. BossEncounterController fades boss music BEFORE RunDefeatSequenceAsync completes & restores ambience afterwards
            AudioSource musicIntroSrc = CreateObject("MusicIntroSrc").AddComponent<AudioSource>();
            musicIntroSrc.volume = 0.75f;
            AudioSource musicLoopSrc = CreateObject("MusicLoopSrc").AddComponent<AudioSource>();
            musicLoopSrc.volume = 0.75f;
            AudioSource ambSrc = CreateObject("ArenaAmbienceSrc").AddComponent<AudioSource>();
            ambSrc.volume = 0.45f;

            DeathBossController freshBoss = CreateBoss(player.Controller, new Vector2(5f, 3.5f), out _, out _, out _);
            var pendingDefeat = new AwaitableCompletionSource();
            bool musicAlreadyFadingWhenDefeatStarted = false;
            freshBoss.DefeatSequenceRunner = ct =>
            {
                ct.Register(() => pendingDefeat.TrySetCanceled());
                return pendingDefeat.Awaitable;
            };

            BossEncounterController encounter = CreateObject("EncounterAudioTest").AddComponent<BossEncounterController>();
            encounter.Configure(
                runSession: null,
                player: player.Controller,
                bounds: bounds,
                data: data,
                playerInput: player.Input,
                musicIntroSource: musicIntroSrc,
                musicLoopSource: musicLoopSrc,
                sfxSource: encSfx,
                arenaAmbienceSource: ambSrc);
            encounter.SetPhases(new IBossPhase[] { freshBoss });
            BossDeathPlayerTestHarness.InvokePrivateMethod(encounter, "StartBossMusic", false);
            encounter.TickAudioFades(0.6f); // completes duck to 0
            Assert.AreEqual(0f, ambSrc.volume, 1e-3f, "ArenaAmbienceSource must duck smoothly during boss music.");
            Assert.IsTrue(encounter.IsBossMusicPlaying);

            encounter.StartEncounter();
            Assert.IsTrue(freshBoss.Health.TakeDamage(new DamageInfo(9999, 1, 0f, 0f, true, player.PlayerGo)));
            musicAlreadyFadingWhenDefeatStarted = !encounter.IsBossMusicPlaying && encounter.IsBossMusicFadingOut;
            Assert.IsTrue(musicAlreadyFadingWhenDefeatStarted,
                "Boss music must begin fading out immediately when final defeat starts (BEFORE RunDefeatSequenceAsync finishes).");

            encounter.TickAudioFades(0.4f); // halfway through 0.8s fade
            Assert.Less(musicLoopSrc.volume, 0.75f);
            Assert.Greater(musicLoopSrc.volume, 0.05f);

            encounter.TickAudioFades(0.5f); // finishes 0.8s fade cleanly
            Assert.IsFalse(encounter.IsBossMusicFadingOut);

            pendingDefeat.TrySetResult();
            encounter.TickAudioFades(1.0f); // restores ArenaAmbienceSource after defeat
            Assert.AreEqual(0.45f, ambSrc.volume, 1e-3f, "ArenaAmbienceSource must smoothly restore after defeat.");

            // 5. Melee hit-impact SFX enforces >= 45ms cooldown and +/-5% pitch jitter
            DeathBossController hitBoss = CreateBoss(player.Controller, new Vector2(4f, 3.5f), out _, out _, out GameObject hitBossGo);
            float hitNow = 1.0f;
            hitBoss.Clock = () => hitNow;
            hitBoss.RandomRange = (min, max) => (min + max) * 0.5f;
            hitBoss.BeginCombat();

            Assert.IsTrue(hitBoss.Health.TakeDamage(new DamageInfo(10, 1, 0f, 0f, false, hitBossGo)));
            Assert.AreEqual(1, hitBoss.HitImpactSfxPlayCount);
            Assert.That(hitBoss.LastHitImpactSfxPitch, Is.InRange(0.95f, 1.05f));

            hitNow = 1.02f; // 20ms < 45ms -> suppressed by cooldown
            Assert.IsTrue(hitBoss.Health.TakeDamage(new DamageInfo(10, 1, 0f, 0f, false, hitBossGo)));
            Assert.AreEqual(1, hitBoss.HitImpactSfxPlayCount, "Hit-impact SFX must enforce >= 45ms cooldown.");

            hitNow = 1.06f; // 60ms >= 45ms -> plays again
            Assert.IsTrue(hitBoss.Health.TakeDamage(new DamageInfo(10, 1, 0f, 0f, true, hitBossGo)));
            Assert.AreEqual(2, hitBoss.HitImpactSfxPlayCount);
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
            BossDeathPlayerTestHarness.SetPrivateField(data, "_maxHealth", 1000);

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

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            _created.Add(obj);
            return obj;
        }
    }
}
