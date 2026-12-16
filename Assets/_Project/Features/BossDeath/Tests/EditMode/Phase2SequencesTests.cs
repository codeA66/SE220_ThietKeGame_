using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.RunFlow;
using DeadCells.VFX;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace DeadCells.BossDeath.Tests
{
    public sealed class Phase2SequencesTests
    {
        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();
        private GameObject _root;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("__Phase2SequencesTests");
            _created.Add(_root);
            Time.timeScale = 1f;
            AudioSettingsService.SetVoDuckNormalized(0f);
        }

        [TearDown]
        public void TearDown()
        {
            BossDamagePopup.ClearPoolForTests();
            AudioSettingsService.SetVoDuckNormalized(0f);
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_created[i]);
                }
            }

            _created.Clear();
            Time.timeScale = 1f;
        }

        [Test]
        public void Phase2AwakeningSequence_Runs6sCutscene_SetsTitleCard_RefillsHud_AndRestoresControl()
        {
            SequenceFixture fix = CreateFixture();
            int musicSkipIntroCalls = 0;
            bool lastSkipIntroFlag = true;
            int voCalls = 0;
            bool remnantCollected = false;

            var seq = new Phase2AwakeningSequence();
            var settings = BuildAwakeningSettings(fix, skipHeld: false);
            settings.StartPhase2Music = skipIntro =>
            {
                musicSkipIntroCalls++;
                lastSkipIntroFlag = skipIntro;
            };
            settings.PlayVo = (_, _, _) => voCalls++;
            settings.CollectVitalityRemnantIfNeeded = () => remnantCollected = true;

            Awaitable<bool> task = seq.RunAsync(settings, CancellationToken.None);
            Assert.IsTrue(task.GetAwaiter().IsCompleted);
            Assert.IsTrue(task.GetAwaiter().GetResult());

            Assert.IsFalse(seq.WasSkipped);
            Assert.IsTrue(seq.CompletedSuccessfully);
            Assert.IsTrue(seq.MusicStarted);
            Assert.AreEqual(1, musicSkipIntroCalls);
            Assert.IsFalse(lastSkipIntroFlag);
            Assert.GreaterOrEqual(voCalls, 2);
            Assert.IsTrue(remnantCollected);

            Assert.LessOrEqual(fix.Player.Controller.transform.position.x, BossEncounterController.AmbushHeroClampMaxX + 1e-4f);
            Assert.IsFalse(fix.Phase1.gameObject.activeSelf);
            Assert.IsTrue(fix.Phase2.gameObject.activeSelf);
            Assert.IsFalse(fix.Phase2.Context.IsBossVisualHidden);
            Assert.AreEqual("DEATH, STORM-CROWNED", fix.TitleMain.text);
            Assert.AreEqual("Tử Thần — Lôi Thực", fix.TitleSub.text);
            Assert.AreEqual(1f, fix.BossHud.CurrentFillFraction, 1e-4f);
            Assert.IsTrue(fix.BossHud.IsVisible);
            Assert.AreEqual(1.80f, fix.SkyRig.EclipseSpeedMultiplier, 1e-4f);
            Assert.IsFalse(fix.Player.Controller.IsInForcedLock);
        }

        [Test]
        public void Phase2AwakeningSequence_HoldToSkip_SnapsAtomically_AndRespectsMenuPause()
        {
            SequenceFixture fix = CreateFixture();
            bool skipIntroUsed = false;

            var seq = new Phase2AwakeningSequence();
            var settings = BuildAwakeningSettings(fix, skipHeld: true);
            settings.StartPhase2Music = skip =>
            {
                skipIntroUsed = skip;
                // Menu pause negative control: ResetNonMenuHitStop in finally must NEVER clobber Time.timeScale == 0f while paused
                fix.HitStop.SetMenuPaused(true);
                Time.timeScale = 0f;
            };

            Awaitable<bool> task = seq.RunAsync(settings, CancellationToken.None);
            Assert.IsTrue(task.GetAwaiter().IsCompleted);
            Assert.IsTrue(task.GetAwaiter().GetResult());

            Assert.IsTrue(seq.WasSkipped);
            Assert.IsTrue(seq.AppliedSnap);
            Assert.IsTrue(skipIntroUsed);
            Assert.IsFalse(fix.Phase1.gameObject.activeSelf);
            Assert.IsFalse(fix.Phase2.Context.IsBossVisualHidden);
            Assert.AreEqual(0f, fix.TitleGroup.alpha, 1e-4f);
            Assert.AreEqual(0f, fix.Letterbox.CurrentBarAmount, 1e-4f);
            Assert.AreEqual(1f, fix.BossHud.CurrentFillFraction, 1e-4f);
            Assert.AreEqual(0f, Time.timeScale, 1e-4f, "Menu pause timeScale must stay 0f.");

            fix.HitStop.SetMenuPaused(false);
            Time.timeScale = 1f;
        }

        [Test]
        public void Phase2AwakeningSequence_InactivePhase2OnFirstAwakening_StillRampsBeatE2WakeLight()
        {
            SequenceFixture fix = CreateFixture();
            var p1RimGo = new GameObject("BossRimLight");
            p1RimGo.transform.SetParent(fix.Phase1.transform, false);
            Light2D p1Rim = p1RimGo.AddComponent<Light2D>();
            p1Rim.intensity = 0.35f;
            fix.Phase1.Context.BossRimLight = p1Rim;

            // Mirror DeathArena.unity initial scene state: Boss_Death_Phase2 starts inactive and settings lights are null
            fix.Phase2.gameObject.SetActive(false);

            var seq = new Phase2AwakeningSequence();
            var settings = BuildAwakeningSettings(fix, skipHeld: false);
            settings.BossRimLight = null;
            settings.BossCoreLight = null;

            float peakP1RimIntensity = 0f;
            float peakCoreIntensity = 0f;
            settings.WaitUnscaled = (_, _) =>
            {
                if (p1Rim != null && p1Rim.gameObject.activeInHierarchy)
                {
                    peakP1RimIntensity = Mathf.Max(peakP1RimIntensity, p1Rim.intensity);
                }

                if (fix.CoreLight != null)
                {
                    peakCoreIntensity = Mathf.Max(peakCoreIntensity, fix.CoreLight.intensity);
                }

                return BossUnscaledWait.Completed();
            };

            Awaitable<bool> task = seq.RunAsync(settings, CancellationToken.None);
            Assert.IsTrue(task.GetAwaiter().IsCompleted);
            Assert.IsTrue(task.GetAwaiter().GetResult());
            Assert.GreaterOrEqual(peakP1RimIntensity, 1.30f, "Beat E2 must ramp active Phase 1 corpse rim light when Phase 2 starts inactive.");
            Assert.GreaterOrEqual(peakCoreIntensity, 0.60f, "Beat E2 must resolve Phase 2 core light after PrepareForIntro().");
            Assert.IsTrue(fix.Phase2.gameObject.activeSelf);
        }

        [Test]
        public void Phase2TrueDefeatSequence_DissolvesToZeroCorpse_SetsDawnSky_AndSnapsOnSkip()
        {
            SequenceFixture fix = CreateFixture();
            fix.Phase2.Context.Pools.Prewarm(fix.Phase2.transform);
            fix.Phase2.Context.Pools.RentStormShard()?.Activate(new Vector2(-2f, 2f));
            Assert.AreEqual(1, fix.Phase2.Context.Pools.ActiveStormShardCount);
            fix.CameraFollow.SetCombatOrthoMultiplier(1.12f, 0f);

            bool exitUnlocked = false;
            int voCalls = 0;

            var seq = new Phase2TrueDefeatSequence();
            var settings = new Phase2TrueDefeatSequence.Settings
            {
                Phase2Controller = fix.Phase2,
                Phase2Data = fix.Phase2Data,
                BossTransform = fix.Phase2.transform,
                Player = fix.Player.Controller,
                PlayerInput = fix.Player.Input,
                Bounds = fix.Bounds,
                LeftArenaWall = fix.LeftWall,
                RightArenaWall = fix.RightWall,
                BossHealthBarHud = fix.BossHud,
                BossTitleCanvasGroup = fix.TitleGroup,
                Letterbox = fix.Letterbox,
                ScreenFlashOverlay = fix.Flash,
                CameraFollow = fix.CameraFollow,
                HitStop = fix.HitStop,
                SkyRig = fix.SkyRig,
                ContactShadow = fix.ContactShadow,
                SfxSource = fix.SfxSource,
                VoSource = fix.VoSource,
                PlayVo = (_, _, _) => voCalls++,
                UnlockTrueVictoryExit = () => exitUnlocked = true,
                WaitUnscaled = (_, _) => BossUnscaledWait.Completed(),
                UnscaledDeltaTimeProvider = () => 0.1f
            };

            Awaitable<bool> task = seq.RunAsync(settings, CancellationToken.None);
            Assert.IsTrue(task.GetAwaiter().IsCompleted);
            Assert.IsTrue(task.GetAwaiter().GetResult());

            Assert.IsTrue(seq.CompletedSuccessfully);
            Assert.IsTrue(seq.PlayedWinJingle);
            Assert.IsTrue(exitUnlocked);
            Assert.GreaterOrEqual(voCalls, 1);
            Assert.AreEqual(0, fix.Phase2.Context.Pools.TotalActiveCount);
            Assert.IsTrue(fix.Phase2.Context.IsBossVisualHidden);
            Assert.IsFalse(fix.Phase2.Context.IsBossCorpseOnGround);
            Assert.AreEqual(0.05f, fix.SkyRig.EclipseSpeedMultiplier, 1e-4f);
            Assert.AreEqual(1f, fix.CameraFollow.CombatOrthoMultiplier, 1e-4f);
            Assert.IsFalse(fix.ContactShadow.ShadowRenderer.enabled);

            // Skip snap path under IsMenuPaused preserves timeScale = 0f
            SetSkipHeld(fix.Player.Input, true);
            settings.UnlockTrueVictoryExit = () =>
            {
                exitUnlocked = true;
                fix.HitStop.SetMenuPaused(true);
                Time.timeScale = 0f;
            };
            var skipSeq = new Phase2TrueDefeatSequence();
            Awaitable<bool> skipTask = skipSeq.RunAsync(settings, CancellationToken.None);
            Assert.IsTrue(skipTask.GetAwaiter().GetResult());
            Assert.IsTrue(skipSeq.WasSkipped);
            Assert.IsTrue(skipSeq.AppliedSnap);
            Assert.AreEqual(0f, Time.timeScale, 1e-4f);
            fix.HitStop.SetMenuPaused(false);
            Time.timeScale = 1f;
        }

        [Test]
        public void EncounterController_FakeVictoryAmbush_DrivesVoDucking_AndKeepsSinglePhaseUntouched()
        {
            SequenceFixture fix = CreateFixture();
            AudioClip mockVo = AudioClip.Create("vo_mock", 44100, 1, 44100, false);
            _created.Add(mockVo);

            // 1. Runtime VO ducking math via BossEncounterController.PlayVoWithDuckAndCaption + TickAudioFades
            fix.Encounter.PlayVoWithDuckAndCaption(mockVo, "vo_boss2_ambush_mock", "Mock");
            for (int i = 0; i < 6; i++)
            {
                fix.Encounter.TickAudioFades(0.02f);
            }

            float musicDuck = AudioSettingsService.GetVoDuckMultiplier(AudioBus.Music);
            float ambDuck = AudioSettingsService.GetVoDuckMultiplier(AudioBus.Ambience);
            Assert.Less(musicDuck, 0.70f, "VO duck should attenuate Music toward -4 dB (0.631).");
            Assert.Less(ambDuck, 0.78f, "VO duck should attenuate Ambience toward -3 dB (0.708).");

            fix.Encounter.AbortAndCleanup();
            Assert.AreEqual(1f, AudioSettingsService.GetVoDuckMultiplier(AudioBus.Music), 1e-4f);
            Assert.AreEqual(1f, AudioSettingsService.GetVoDuckMultiplier(AudioBus.Ambience), 1e-4f);

            // 2. Full FakeVictoryExitAmbush handoff using default Phase2AwakeningSequence (PhaseTransitionSequence == null)
            SequenceFixture handoffFix = CreateFixture();
            handoffFix.Encounter.PhaseTransitionSequence = null;
            handoffFix.Encounter.WaitUnscaled = (_, _) => BossUnscaledWait.Completed();
            handoffFix.Encounter.UnscaledDeltaTimeProvider = () => 0.1f;

            handoffFix.Encounter.SetPhases(new IBossPhase[] { handoffFix.Phase1, handoffFix.Phase2 });
            handoffFix.Encounter.StartEncounter();
            Assert.IsTrue(handoffFix.Phase1.Health.TakeDamage(new DamageInfo(5000, 1, 0f, 0f, true, _root)));
            Assert.AreEqual(BossEncounterState.FakeVictoryLure, handoffFix.Encounter.State);
            Assert.IsFalse(handoffFix.ExitTrigger.GetComponent<Collider2D>().enabled);

            // Cross ambush X-sweep -> runs Phase2AwakeningSequence -> Phase 2 active fighting
            handoffFix.Player.Controller.TeleportTo(new Vector2(11.3f, 0f), 1);
            InvokePrivateMethod(handoffFix.Encounter, "Update");
            Assert.AreEqual(BossEncounterState.Fighting, handoffFix.Encounter.State);
            Assert.AreSame(handoffFix.Phase2, handoffFix.Encounter.ActivePhase);
            Assert.IsTrue(handoffFix.Phase2.IsCombatActive);

            // Defeat Phase 2 -> P2TrueDefeatState -> DAExit unlocked
            handoffFix.Phase2.TrueDefeatState.WaitUnscaled = (_, _) => BossUnscaledWait.Completed();
            handoffFix.Phase2.TrueDefeatState.UnscaledDeltaTimeProvider = () => 0.1f;
            Assert.IsTrue(handoffFix.Phase2.Health.TakeDamage(new DamageInfo(5000, 1, 0f, 0f, true, _root)));
            Assert.AreEqual(BossEncounterState.Completed, handoffFix.Encounter.State);
            Assert.IsTrue(handoffFix.Encounter.IsExitUnlocked);
            Assert.IsTrue(handoffFix.ExitTrigger.GetComponent<Collider2D>().enabled);
        }

        [Test]
        public void Shaders_Sprites_And30AudioAssets_ComplyWithUrp2dAndPhase2Manifest()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

            string dissolvePath = Path.Combine(projectRoot, "Assets", "_Project", "Art", "Shaders", "BossMetamorphosisDissolve2D.shader");
            string lightningPath = Path.Combine(projectRoot, "Assets", "_Project", "Art", "Shaders", "StormLightningArc2D.shader");
            Assert.IsTrue(File.Exists(dissolvePath), "Missing BossMetamorphosisDissolve2D.shader");
            Assert.IsTrue(File.Exists(lightningPath), "Missing StormLightningArc2D.shader");

            string dissolveSrc = File.ReadAllText(dissolvePath);
            string lightningSrc = File.ReadAllText(lightningPath);
            Assert.IsTrue(dissolveSrc.Contains("Core2D.hlsl"));
            Assert.IsTrue(dissolveSrc.Contains("Normals2DCommon.hlsl"));
            Assert.IsFalse(dissolveSrc.Contains("_MainTex_TexelSize"));
            Assert.IsFalse(lightningSrc.Contains("_MainTex_TexelSize"));
            Assert.IsTrue(lightningSrc.Contains("clamp(_JitterHz, 0.5, 3.0)"));

            // Verify byte-identical UnityPerMaterial CBUFFER across both passes of Dissolve shader
            MatchCollection cbuffers = Regex.Matches(dissolveSrc, @"CBUFFER_START\(UnityPerMaterial\)([\s\S]*?)CBUFFER_END");
            Assert.AreEqual(2, cbuffers.Count);
            string cb0 = Regex.Replace(cbuffers[0].Groups[1].Value, @"\s+", " ").Trim();
            string cb1 = Regex.Replace(cbuffers[1].Groups[1].Value, @"\s+", " ").Trim();
            Assert.AreEqual(cb0, cb1, "Dissolve shader passes must share identical UnityPerMaterial CBUFFER.");

            // Verify all 26 Phase 2 sprite/normal/VFX/LUT PNGs + dimensions
            string spriteDir = Path.Combine(projectRoot, "Assets", "_Project", "Art", "Characters", "Bosses", "Death", "Phase2");
            var expectedPngs = new (string name, int w, int h)[]
            {
                ("spr_bossdeath_p2_idle_01.png", 1408, 312),
                ("spr_bossdeath_p2_idle_01_normal.png", 1408, 312),
                ("spr_bossdeath_p2_move_01.png", 1584, 624),
                ("spr_bossdeath_p2_move_01_normal.png", 1584, 624),
                ("spr_bossdeath_p2_awaken_01.png", 1408, 624),
                ("spr_bossdeath_p2_awaken_01_normal.png", 1408, 624),
                ("spr_bossdeath_p2_dive_01.png", 1680, 624),
                ("spr_bossdeath_p2_dive_01_normal.png", 1680, 624),
                ("spr_bossdeath_p2_spire_01.png", 1232, 624),
                ("spr_bossdeath_p2_spire_01_normal.png", 1232, 624),
                ("spr_bossdeath_p2_blinkreap_01.png", 2112, 624),
                ("spr_bossdeath_p2_blinkreap_01_normal.png", 2112, 624),
                ("spr_bossdeath_p2_crossrend_01.png", 1456, 624),
                ("spr_bossdeath_p2_crossrend_01_normal.png", 1456, 624),
                ("spr_bossdeath_p2_lance_01.png", 1440, 624),
                ("spr_bossdeath_p2_lance_01_normal.png", 1440, 624),
                ("spr_bossdeath_p2_ult_overdrive_01.png", 1664, 624),
                ("spr_bossdeath_p2_ult_overdrive_01_normal.png", 1664, 624),
                ("spr_bossdeath_p2_stun_defeat_01.png", 1584, 624),
                ("spr_bossdeath_p2_stun_defeat_01_normal.png", 1584, 624),
                ("spr_bossdeath_p2_shards_01.png", 192, 48),
                ("spr_bossdeath_p2_shards_01_normal.png", 192, 48),
                ("vfx_bossdeath_p2_slashes_01.png", 1536, 320),
                ("vfx_bossdeath_p2_telegraphs_01.png", 512, 256),
                ("vfx_bossdeath_p2_judgement_01.png", 1536, 512),
                ("Pal_BossDeathP2_LUT.png", 256, 4)
            };

            for (int i = 0; i < expectedPngs.Length; i++)
            {
                string p = Path.Combine(spriteDir, expectedPngs[i].name);
                Assert.IsTrue(File.Exists(p), $"Missing Phase 2 PNG: {expectedPngs[i].name}");
                ReadPngDimensions(p, out int w, out int h);
                Assert.AreEqual(expectedPngs[i].w, w, $"Width mismatch for {expectedPngs[i].name}");
                Assert.AreEqual(expectedPngs[i].h, h, $"Height mismatch for {expectedPngs[i].name}");
            }

            // Verify all 30 Phase 2 audio files exist
            string audioDir = Path.Combine(projectRoot, "Assets", "_Project", "Features", "BossDeath", "Audio", "Phase2");
            string[] expectedAudio =
            {
                "mus_boss2_eclipse_intro_01.ogg",
                "mus_boss2_eclipse_loop_01.ogg",
                "mus_boss2_overdrive_stem_01.ogg",
                "amb_boss2_eclipse_storm_01.ogg",
                "vo_boss2_ambush_mock_01.wav",
                "vo_boss2_awakening_roar_01.wav",
                "vo_boss2_overdrive_scream_01.wav",
                "vo_boss2_final_death_01.wav",
                "sfx_boss2_falsevic_tremor_01.wav",
                "sfx_boss2_door_slam_01.wav",
                "sfx_boss2_corpse_levitate_01.wav",
                "sfx_boss2_heartbeat_riser_01.wav",
                "sfx_boss2_eclipse_drop_01.wav",
                "sfx_boss2_overdrive_shift_01.wav",
                "sfx_boss2_eclipse_shatter_01.wav",
                "sfx_boss2_crown_drop_01.wav",
                "sfx_boss2_true_victory_01.wav",
                "sfx_boss2_plunge_warn_01.wav",
                "sfx_boss2_plunge_slam_01.wav",
                "sfx_boss2_shockwave_crawl_01.wav",
                "sfx_boss2_lightning_warn_01.wav",
                "sfx_boss2_lightning_strike_01.wav",
                "sfx_boss2_lightning_strike_02.wav",
                "sfx_boss2_blink_charge_01.wav",
                "sfx_boss2_blink_slash_01.wav",
                "sfx_boss2_crossrend_cast_01.wav",
                "sfx_boss2_shard_shatter_01.wav",
                "sfx_boss2_supernova_charge_01.wav",
                "sfx_boss2_supernova_release_01.wav",
                "sfx_boss2_interrupt_stagger_01.wav"
            };

            for (int i = 0; i < expectedAudio.Length; i++)
            {
                string ap = Path.Combine(audioDir, expectedAudio[i]);
                Assert.IsTrue(File.Exists(ap), $"Missing Phase 2 audio asset: {expectedAudio[i]}");
            }
        }

        [Test]
        public void DefeatLightningFx_Phase2CrimsonGoldPalette_PreservesPhase1CyanDefault()
        {
            var root = new GameObject("LightningPaletteTest");
            _created.Add(root);

            LineRenderer primary = new GameObject("Primary").AddComponent<LineRenderer>();
            primary.transform.SetParent(root.transform, false);
            LineRenderer outer = new GameObject("Outer").AddComponent<LineRenderer>();
            outer.transform.SetParent(root.transform, false);
            LineRenderer branchL = new GameObject("BranchL").AddComponent<LineRenderer>();
            branchL.transform.SetParent(root.transform, false);
            LineRenderer branchR = new GameObject("BranchR").AddComponent<LineRenderer>();
            branchR.transform.SetParent(root.transform, false);
            SpriteRenderer beam = new GameObject("Beam").AddComponent<SpriteRenderer>();
            beam.transform.SetParent(root.transform, false);
            SpriteRenderer halo = new GameObject("Halo").AddComponent<SpriteRenderer>();
            halo.transform.SetParent(root.transform, false);
            Light2D strikeLight = new GameObject("Light").AddComponent<Light2D>();
            strikeLight.transform.SetParent(root.transform, false);
            Color phase1LightOrig = new Color32(156, 246, 255, 255);
            strikeLight.color = phase1LightOrig;

            var fx = root.AddComponent<DeathDefeatLightningFx>();
            fx.Configure(primary, branchL, branchR, beam, halo, strikeLight, null, 3.2f, outer);

            // 1. Default Phase 1 strike: #FFFFFF/#E0F8FF core + #7B1EFF violet corona + alpha caps + orthogonal 32-PPU staircase
            primary.widthCurve = new AnimationCurve(new Keyframe(0f, 0.20f), new Keyframe(1f, 0.10f));
            fx.Configure(primary, branchL, branchR, beam, halo, strikeLight, null, 3.2f, outer);
            Assert.AreEqual(1f, primary.widthCurve.Evaluate(0f), 1e-3f, "Configure must normalize non-unit LineRenderer widthCurve.");

            fx.PlayStrike(new Vector2(3.5f, 2.75f), new Vector2(6.5f, 8.75f));
            Assert.AreEqual(DeathLightningPalette.Phase1SpectralCyan, fx.ActivePalette);
            Assert.Greater(primary.endColor.b, primary.endColor.r, "Phase 1 default bolt end must stay cyan-white.");
            Assert.Greater(outer.startColor.b, outer.startColor.g, "Phase 1 outer corona must use electric-violet #7B1EFF.");
            Assert.LessOrEqual(beam.color.a, 0.245f, "Phase 1 beam alpha must stay <= 0.24.");
            Assert.LessOrEqual(halo.color.a, 0.325f, "Phase 1 impact halo alpha must stay <= 0.32.");
            Assert.AreEqual(0, primary.numCornerVertices, "Pixel-stepped bolt must use 0 corner vertices.");
            Assert.AreEqual(phase1LightOrig.b, strikeLight.color.b, 0.02f);

            // Verify 100% strict orthogonal 32-PPU staircase (ALL consecutive vertices including 10->11 share exact X or exact Y)
            var pts = new Vector3[primary.positionCount];
            primary.GetPositions(pts);
            Assert.AreEqual(12, pts.Length);
            for (int i = 1; i < pts.Length; i++)
            {
                bool verticalDrop = Mathf.Abs(pts[i].x - pts[i - 1].x) < 1e-4f;
                bool horizontalLedge = Mathf.Abs(pts[i].y - pts[i - 1].y) < 1e-4f;
                Assert.IsTrue(verticalDrop || horizontalLedge,
                    $"Phase 1 staircase segment {i - 1}->{i} must be strictly orthogonal, got {pts[i - 1]} -> {pts[i]}.");
            }

            float p1PrimaryWidth = primary.widthMultiplier;
            float p1OuterWidth = outer.widthMultiplier;

            // 2. Phase 2 Crimson-Gold Eclipse strike (wider dramatic bolt & warm gold/crimson colors)
            fx.PlayStrike(new Vector2(3.5f, 2.75f), new Vector2(3.5f, 8.75f), DeathDefeatLightningFx.DefaultStrikeDurationSeconds, DeathLightningPalette.Phase2CrimsonGoldEclipse);
            Assert.AreEqual(DeathLightningPalette.Phase2CrimsonGoldEclipse, fx.ActivePalette);
            Assert.Greater(primary.startColor.r, primary.startColor.b, "Phase 2 core must be white-gold.");
            Assert.Greater(outer.endColor.r, outer.endColor.b, "Phase 2 outer corona must be crimson-dominant.");
            Assert.Greater(beam.color.r, beam.color.b, "Phase 2 volumetric shaft must be warm golden-crimson.");
            Assert.Greater(strikeLight.color.r, strikeLight.color.b, "Phase 2 strike light must be warm gold.");
            Assert.Greater(primary.widthMultiplier, p1PrimaryWidth, "Phase 2 zenith bolt must be wider than Phase 1.");
            Assert.Greater(outer.widthMultiplier, p1OuterWidth, "Phase 2 outer corona must be wider than Phase 1.");

            // 3. ClearImmediate resets palette & strike light; subsequent Phase 1 strike restores parity defaults
            fx.ClearImmediate();
            Assert.AreEqual(DeathLightningPalette.Phase1SpectralCyan, fx.ActivePalette, "ClearImmediate must reset palette to Phase 1 default.");
            Assert.AreEqual(phase1LightOrig.b, strikeLight.color.b, 0.02f);
            fx.PlayStrike(new Vector2(4.5f, 2.0f), new Vector2(4.5f, 8.0f));
            Assert.AreEqual(DeathLightningPalette.Phase1SpectralCyan, fx.ActivePalette);
            Assert.Greater(primary.endColor.b, primary.endColor.r, "Phase 1 default must remain cyan-white after Phase 2 strike.");
            Assert.LessOrEqual(beam.color.a, 0.245f);
        }

        [Test]
        public void DeathAnimatorBridge_P2ControllerClips_AndMpbFlashDissolveCoexistence()
        {
            var go = new GameObject("AnimatorBridgeSeamTest");
            _created.Add(go);
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            Animator anim = go.AddComponent<Animator>();

            // 1. Headless fallback (null controller) must know all 14 p2_* clips with accurate loop/duration specs
            var headless = new DeathAnimatorBridge(null, sr);
            headless.PlayState("p2_idle", 1f);
            headless.Tick(2.0f);
            Assert.IsFalse(headless.IsCurrentStateFinished(), "p2_idle must loop in headless DefaultClipSpecs.");
            headless.PlayState("p2_dive", 1f);
            headless.Tick(0.10f);
            Assert.IsFalse(headless.IsCurrentStateFinished(), "p2_dive (14f @ 30fps = 0.467s) must NOT finish after 0.10s.");
            headless.Tick(0.45f);
            Assert.IsTrue(headless.IsCurrentStateFinished(), "p2_dive must finish after 0.55s.");

            // 2. Runtime controller binding with BossDeathP2.controller + MPB Flash & Dissolve coexistence
            RuntimeAnimatorController p2Ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
                "Assets/_Project/Features/BossDeath/Animations/Phase2/BossDeathP2.controller");
            Assert.IsNotNull(p2Ctrl, "Missing BossDeathP2.controller.");
            anim.runtimeAnimatorController = p2Ctrl;

            var bridge = new DeathAnimatorBridge(anim, sr);
            bridge.PlayState("p2_move", 1f);
            bridge.Tick(1.0f);
            Assert.IsFalse(bridge.IsCurrentStateFinished(), "p2_move must loop with BossDeathP2.controller.");

            bridge.SetDissolve(0.65f, 0.90f);
            bridge.PulseHitFlash(0.10f);
            var mpb = new MaterialPropertyBlock();
            sr.GetPropertyBlock(mpb);
            Assert.AreEqual(0.65f, mpb.GetFloat("_DissolveAmount"), 1e-4f, "PulseHitFlash must not clobber _DissolveAmount.");
            Assert.AreEqual(0.90f, mpb.GetFloat("_VerticalBias"), 1e-4f, "PulseHitFlash must not clobber _VerticalBias.");
            Assert.AreEqual(1.0f, mpb.GetFloat("_Flash"), 1e-4f, "PulseHitFlash must set _Flash to 1.");

            bridge.SetDissolve(0.40f, 0.35f);
            sr.GetPropertyBlock(mpb);
            Assert.AreEqual(1.0f, mpb.GetFloat("_Flash"), 1e-4f, "SetDissolve must not clobber _Flash.");
            Assert.AreEqual(0.40f, mpb.GetFloat("_DissolveAmount"), 1e-4f);
        }

        [Test]
        public void DeathPhase2Context_SuppressAndRestorePhase1Fx_ReleasesVfxPoolCleanly()
        {
            SequenceFixture fix = CreateFixture();
            string[] fxNames =
            {
                "DeathArena_fogFX",
                "DeathArena_spectreFX",
                "DeathArena_glowFX",
                "DeathArena_ghostFX",
                "DeathArena_phantomFX",
                "DeathArena_spectreLoopFX"
            };
            var fxGos = new List<GameObject>(fxNames.Length);
            for (int i = 0; i < fxNames.Length; i++)
            {
                var go = new GameObject(fxNames[i]);
                _created.Add(go);
                fxGos.Add(go);
            }

            var spawnerGo = new GameObject("VfxSpawnerSeamTest");
            _created.Add(spawnerGo);
            VfxSpawner spawner = spawnerGo.AddComponent<VfxSpawner>();

            VfxDefinition vfxDef = AssetDatabase.LoadAssetAtPath<VfxDefinition>(
                "Assets/_Project/Features/BossDeath/Data/DeathVfxConfigs/Vfx_Death_SoulBlastExplosion.asset");
            Assert.IsNotNull(vfxDef);

            // Bind real VfxSpawner to _vfx before InitializeForTests so DeathPhase2Context.Vfx uses it cleanly
            FieldInfo vfxField = typeof(DeathPhase2Controller).GetField("_vfx", BindingFlags.Instance | BindingFlags.NonPublic);
            vfxField?.SetValue(fix.Phase2, spawner);
            fix.Phase2.InitializeForTests(fix.Phase2Data, fix.Bounds, fix.Player.Controller, new SeededGameRandom(7u));
            DeathPhase2Context ctx = fix.Phase2.Context;
            Assert.AreSame(spawner, ctx.Vfx);

            // Negative Control: clearActiveVfxPool == false keeps active VFX alive while still hiding all 6 sky roots
            PooledVfx activeKeep = spawner.PlayHandle(vfxDef, Vector3.zero);
            Assert.IsNotNull(activeKeep);
            uint keepToken = activeKeep.PlaybackToken;
            ctx.SuppressPhase1LingeringFx(clearActiveVfxPool: false);
            Assert.IsTrue(activeKeep.IsPlayingToken(keepToken), "clearActiveVfxPool=false must leave active VFX running.");
            for (int i = 0; i < fxGos.Count; i++)
            {
                Assert.IsFalse(fxGos[i].activeSelf, $"Expected '{fxNames[i]}' to be hidden.");
            }

            // Positive Control: clearActiveVfxPool == true releases pool via ReleaseAllActive & invalidates PlaybackToken
            ctx.SuppressPhase1LingeringFx(clearActiveVfxPool: true);
            Assert.IsFalse(activeKeep.IsPlayingToken(keepToken), "clearActiveVfxPool=true must invalidate stale PlaybackToken.");
            Assert.IsFalse(activeKeep.gameObject.activeSelf);

            // Restore brings all 6 Phase 1 sky roots back and is idempotent
            ctx.RestoreSuppressedPhase1Fx();
            for (int i = 0; i < fxGos.Count; i++)
            {
                Assert.IsTrue(fxGos[i].activeSelf, $"Expected '{fxNames[i]}' to restore active state.");
            }

            ctx.RestoreSuppressedPhase1Fx();
        }

        [Test]
        public void HealthDamageAmountModifier_PreventsLethalThroughDR_AndBossContactShadowTracksPhase2()
        {
            // 1. Health.DamageAmountModifier evaluates BEFORE LethalInterceptor (prevents lethal bypass through 50% DR)
            var hGo = new GameObject("HealthDrSeamTest");
            _created.Add(hGo);
            Health h = hGo.AddComponent<Health>();
            h.Initialize(100, invulnerabilityAfterHit: 0.5f);
            h.RestoreLivingHealth(100, 40);

            bool lethalFired = false;
            int changedCount = 0;
            h.DamageAmountModifier = info => Mathf.Max(1, info.Amount - Mathf.FloorToInt(info.Amount * 0.5f));
            h.LethalInterceptor = _ => { lethalFired = true; return true; };
            h.Changed += (_, _) => changedCount++;

            Assert.IsTrue(h.TakeDamage(new DamageInfo(50, 1, 0f, 0f, false, null)));
            Assert.IsFalse(lethalFired, "50% DR on 50 dmg (effective 25) against 40 HP must NOT trigger LethalInterceptor.");
            Assert.AreEqual(15, h.Current, "HP must land cleanly at 15 (40 - 25).");
            Assert.AreEqual(1, changedCount, "Health.Changed must fire exactly once (no double RestoreLivingHealth fire).");
            Assert.IsTrue(h.IsInvulnerable, "Post-hit invulnerability must NOT be wiped by DR.");

            // 2. BossArenaContactShadow dynamically switches to Phase 2 when Phase 1 is deactivated & Phase 2 is active/visible
            SequenceFixture fix = CreateFixture();
            fix.Phase1.gameObject.SetActive(true);
            fix.Phase1.Context.SetBossVisualVisible(true);
            fix.Phase2.gameObject.SetActive(true);
            fix.Phase2.Context.SetBossVisualVisible(false); // Unawakened hidden Phase 2 during Beats E1-E3
            fix.ContactShadow.SetPhase2Source(fix.Phase2);
            fix.ContactShadow.SyncNow(0f);
            Assert.IsTrue(fix.ContactShadow.ShadowRenderer.enabled,
                "Hidden unawakened Phase 2 must NOT suppress Phase 1 contact shadow during Beats E1-E3.");

            // Awakening complete: Phase 1 deactivated, Phase 2 active & visible at X = -4.25
            var rimGo = new GameObject("StageRim", typeof(SpriteRenderer));
            rimGo.transform.SetParent(fix.ContactShadow.transform, false);
            SpriteRenderer rimSr = rimGo.GetComponent<SpriteRenderer>();
            FieldInfo rimField = typeof(BossArenaContactShadow).GetField("_stageRimRenderer", BindingFlags.Instance | BindingFlags.NonPublic);
            rimField?.SetValue(fix.ContactShadow, rimSr);

            fix.Phase1.gameObject.SetActive(false);
            fix.Phase2.transform.position = new Vector3(-4.25f, 3.5f, 0f);
            fix.Phase2.Context.SetBossVisualVisible(true);
            fix.Phase2.Context.CurrentStage = DeathPhase2Stage.Stage2A;
            fix.ContactShadow.SyncNow(0f);
            Assert.IsTrue(fix.ContactShadow.ShadowRenderer.enabled,
                "Contact shadow must stay visible and switch target to active Phase 2 after Phase 1 deactivates.");
            Assert.AreEqual(-4.25f, fix.ContactShadow.transform.position.x, 0.05f,
                "Contact shadow X must track Phase 2 transform position.");
            Assert.Greater(rimSr.color.r, 0.70f, "Stage 2A floor rim must glow Eclipse Crimson (#D12F3F), not Phase 1 violet.");
            Assert.Greater(rimSr.color.r, rimSr.color.b * 2.0f, "Stage 2A floor rim must NOT carry Phase 1 violet blue dominance.");

            fix.Phase2.Context.CurrentStage = DeathPhase2Stage.Stage2B;
            fix.ContactShadow.SyncNow(0f);
            Assert.Greater(rimSr.color.r, 0.85f, "Stage 2B Overdrive floor rim must glow Molten Gold (#F69F00).");
            Assert.Greater(rimSr.color.g, 0.50f, "Stage 2B Overdrive floor rim must have warm gold green channel.");
            Assert.Less(rimSr.color.b, 0.10f, "Stage 2B Overdrive floor rim must NOT carry Phase 1 violet blue channel.");
        }

        [Test]
        public void BossEncounterController_SwapArenaAmbience_SwapsToStormAndRestoresPhase1Ambience()
        {
            SequenceFixture fix = CreateFixture();
            AudioClip p1Amb = AudioClip.Create("p1_amb", 4410, 1, 44100, false);
            AudioClip p2Storm = AudioClip.Create("p2_storm", 4410, 1, 44100, false);
            _created.Add(p1Amb);
            _created.Add(p2Storm);

            var ambGo = new GameObject("ArenaAmbienceSource");
            ambGo.transform.SetParent(fix.Encounter.transform, false);
            AudioSource ambSrc = ambGo.AddComponent<AudioSource>();
            ambSrc.clip = p1Amb;
            ambSrc.volume = 0.7f;

            // Bind _arenaAmbienceSource via reflection for headless EditMode seam check
            FieldInfo ambField = typeof(BossEncounterController).GetField("_arenaAmbienceSource", BindingFlags.Instance | BindingFlags.NonPublic);
            ambField?.SetValue(fix.Encounter, ambSrc);

            // Swap to Phase 2 Eclipse Storm ambience
            fix.Encounter.SwapArenaAmbience(p2Storm, 0.45f, 0f);
            Assert.AreSame(p2Storm, ambSrc.clip, "SwapArenaAmbience must switch clip to Phase 2 EclipseStormAmbience.");

            // Negative Control: null clip does not wipe active clip
            fix.Encounter.SwapArenaAmbience(null, 0.25f, 0f);
            Assert.AreSame(p2Storm, ambSrc.clip, "Null clip passed to SwapArenaAmbience must preserve active clip.");

            // AbortAndCleanup restores base Phase 1 arena ambience clip cleanly
            fix.Encounter.AbortAndCleanup();
            Assert.AreSame(p1Amb, ambSrc.clip, "AbortAndCleanup must restore base Phase 1 arena ambience clip.");
        }

        [Test]
        public void Phase2AwakeningSequence_UsesCrimsonGoldLightning_AndCleansRuntimeFxOnFinishSkipAndCancel()
        {
            SequenceFixture fix = CreateFixture();
            var fxGo = new GameObject("DefeatLightningFxTest");
            fxGo.transform.SetParent(_root.transform);
            LineRenderer primary = new GameObject("Primary").AddComponent<LineRenderer>();
            primary.transform.SetParent(fxGo.transform, false);
            var fx = fxGo.AddComponent<DeathDefeatLightningFx>();
            fx.Configure(primary, null, null, null, null, null);

            // Add SafeAreaContainer under BossHud to verify E5 letterbox lift + full restoration
            var safeGo = new GameObject("SafeAreaContainer", typeof(RectTransform));
            safeGo.transform.SetParent(fix.BossHud.transform, false);
            RectTransform safeRt = safeGo.GetComponent<RectTransform>();
            safeRt.anchorMin = new Vector2(0.04f, 0.04f);
            safeRt.anchorMax = new Vector2(0.96f, 0.96f);

            // 1. Normal completion
            var seq = new Phase2AwakeningSequence();
            var settings = BuildAwakeningSettings(fix, skipHeld: false);
            settings.DefeatLightningFx = fx;
            Assert.IsTrue(seq.RunAsync(settings, CancellationToken.None).GetAwaiter().GetResult());
            Assert.AreEqual(DeathLightningPalette.Phase2CrimsonGoldEclipse, seq.LastLightningPaletteUsed);
            Assert.AreEqual(DeathLightningPalette.Phase2CrimsonGoldEclipse, fx.ActivePalette);
            Assert.IsFalse(seq.HasActiveRuntimeFx);
            Assert.IsNull(GameObject.Find("__Phase2AwakeningRuntimeFx"));
            Assert.AreEqual(0.04f, safeRt.anchorMin.y, 1e-4f, "SafeAreaContainer anchorMin must restore after E6.");
            Assert.AreEqual(Vector3.one, fix.TitleGroup.transform.localScale);

            // 2. Hold-to-Skip atomic snap
            var skipSeq = new Phase2AwakeningSequence();
            var skipSettings = BuildAwakeningSettings(fix, skipHeld: true);
            skipSettings.DefeatLightningFx = fx;
            Assert.IsTrue(skipSeq.RunAsync(skipSettings, CancellationToken.None).GetAwaiter().GetResult());
            Assert.IsTrue(skipSeq.WasSkipped);
            Assert.IsTrue(skipSeq.AppliedSnap);
            Assert.IsFalse(skipSeq.HasActiveRuntimeFx);
            Assert.IsNull(GameObject.Find("__Phase2AwakeningRuntimeFx"));
            Assert.AreEqual(0.04f, safeRt.anchorMin.y, 1e-4f);

            // 3. Cancellation mid-sequence cleans up 100%
            var cts = new CancellationTokenSource();
            int steps = 0;
            var cancelSeq = new Phase2AwakeningSequence();
            var cancelSettings = BuildAwakeningSettings(fix, skipHeld: false);
            cancelSettings.DefeatLightningFx = fx;
            cancelSettings.WaitUnscaled = (_, token) =>
            {
                steps++;
                if (steps >= 4)
                {
                    cts.Cancel();
                }

                token.ThrowIfCancellationRequested();
                return BossUnscaledWait.Completed();
            };

            Assert.IsFalse(cancelSeq.RunAsync(cancelSettings, cts.Token).GetAwaiter().GetResult());
            Assert.IsFalse(cancelSeq.HasActiveRuntimeFx);
            Assert.IsNull(GameObject.Find("__Phase2AwakeningRuntimeFx"));
            Assert.AreEqual(0.04f, safeRt.anchorMin.y, 1e-4f);
            Assert.IsFalse(fix.Player.Controller.IsInForcedLock);
            cts.Dispose();
        }

        [Test]
        public void Phase2TrueDefeatSequence_StormCrownLifecycle_And100PercentCleanupOnFinishSkipAndCancel()
        {
            SequenceFixture fix = CreateFixture();

            Phase2TrueDefeatSequence.Settings BuildDefeatSettings(bool skipHeld)
            {
                SetSkipHeld(fix.Player.Input, skipHeld);
                return new Phase2TrueDefeatSequence.Settings
                {
                    Phase2Controller = fix.Phase2,
                    Phase2Data = fix.Phase2Data,
                    BossTransform = fix.Phase2.transform,
                    Player = fix.Player.Controller,
                    PlayerInput = fix.Player.Input,
                    Bounds = fix.Bounds,
                    LeftArenaWall = fix.LeftWall,
                    RightArenaWall = fix.RightWall,
                    BossHealthBarHud = fix.BossHud,
                    BossTitleCanvasGroup = fix.TitleGroup,
                    Letterbox = fix.Letterbox,
                    ScreenFlashOverlay = fix.Flash,
                    CameraFollow = fix.CameraFollow,
                    HitStop = fix.HitStop,
                    SkyRig = fix.SkyRig,
                    ContactShadow = fix.ContactShadow,
                    SfxSource = fix.SfxSource,
                    VoSource = fix.VoSource,
                    WaitUnscaled = (_, _) => BossUnscaledWait.Completed(),
                    UnscaledDeltaTimeProvider = () => 0.1f
                };
            }

            // 1. Normal completion: Storm-Crown spawns, hits floor, cracks, and cleans up 100%
            var seq = new Phase2TrueDefeatSequence();
            Assert.IsTrue(seq.RunAsync(BuildDefeatSettings(skipHeld: false), CancellationToken.None).GetAwaiter().GetResult());
            Assert.IsTrue(seq.SpawnedStormCrownProp, "F4 must spawn the runtime Storm-Crown prop.");
            Assert.IsTrue(seq.StormCrownImpactedFloor, "F4 Storm-Crown must impact FloorY.");
            Assert.IsTrue(seq.StormCrownCracked, "F4 Storm-Crown must fracture before dissolving to ash.");
            Assert.IsFalse(seq.HasActiveRuntimeFx);
            Assert.IsNull(GameObject.Find("__Phase2TrueDefeatRuntimeFx"));

            // 2. Hold-to-Skip atomic snap cleans up 100%
            var skipSeq = new Phase2TrueDefeatSequence();
            Assert.IsTrue(skipSeq.RunAsync(BuildDefeatSettings(skipHeld: true), CancellationToken.None).GetAwaiter().GetResult());
            Assert.IsTrue(skipSeq.WasSkipped);
            Assert.IsTrue(skipSeq.AppliedSnap);
            Assert.IsFalse(skipSeq.HasActiveRuntimeFx);
            Assert.IsNull(GameObject.Find("__Phase2TrueDefeatRuntimeFx"));

            // 3. Mid-F4 cancellation cleans up Storm-Crown & all runtime FX 100%
            var cts = new CancellationTokenSource();
            int steps = 0;
            var cancelSeq = new Phase2TrueDefeatSequence();
            var cancelSettings = BuildDefeatSettings(skipHeld: false);
            cancelSettings.WaitUnscaled = (_, token) =>
            {
                steps++;
                if (steps >= 40) // cancels right inside F4 while Storm-Crown is active
                {
                    cts.Cancel();
                }

                token.ThrowIfCancellationRequested();
                return BossUnscaledWait.Completed();
            };

            Assert.IsFalse(cancelSeq.RunAsync(cancelSettings, cts.Token).GetAwaiter().GetResult());
            Assert.IsTrue(cancelSeq.SpawnedStormCrownProp, "Cancel test should have reached F4 before canceling.");
            Assert.IsFalse(cancelSeq.HasActiveRuntimeFx, "Runtime Storm-Crown FX must be destroyed on cancellation.");
            Assert.IsNull(GameObject.Find("__Phase2TrueDefeatRuntimeFx"));
            Assert.IsFalse(fix.Player.Controller.IsInForcedLock);
            cts.Dispose();
        }

        [Test]
        public void DeathPhase2Controller_VisualMotionFeel_AppliesOnlyToVisualChild_AndResetsCleanly()
        {
            SequenceFixture fix = CreateFixture();
            var p2Go = new GameObject("BossPhase2MotionTest");
            p2Go.transform.SetParent(_root.transform, false);
            p2Go.transform.position = new Vector3(3.5f, 2.75f, 0f);
            p2Go.AddComponent<Health>();
            p2Go.AddComponent<BoxCollider2D>();
            var visualGo = new GameObject("Visual");
            visualGo.transform.SetParent(p2Go.transform, false);
            visualGo.transform.localPosition = new Vector3(0f, -2.1875f, 0f);
            visualGo.AddComponent<SpriteRenderer>();
            visualGo.AddComponent<Animator>();

            var p2 = p2Go.AddComponent<DeathPhase2Controller>();
            p2.AutoStepInUnityLifecycle = false;
            p2.InitializeForTests(fix.Phase2Data, fix.Bounds, fix.Player.Controller, new SeededGameRandom(7u));

            Transform visual = p2.Context.VisualTransform;
            Assert.IsNotNull(visual);
            Assert.AreNotSame(p2.transform, visual);

            Vector3 baseLocalPos = new Vector3(0f, -2.1875f, 0f);
            Vector3 rootPosBefore = p2.transform.position;

            p2.BeginCombat();
            p2.Context.Motor.SetVelocityForTests(new Vector2(8.0f, 0f));
            for (int i = 0; i < 12; i++)
            {
                p2.Tick(0.05f);
            }

            // Root transform untouched by Tick visual polish; Visual child exhibits hover bob & velocity bank
            Assert.AreEqual(rootPosBefore.x, p2.transform.position.x, 1e-4f);
            Assert.AreEqual(rootPosBefore.y, p2.transform.position.y, 1e-4f);
            Assert.Greater(Mathf.Abs(p2.CurrentVisualBobOffsetY), 0.01f, "Expected smooth hover bob on Visual child.");
            Assert.Less(p2.CurrentVisualBankAngleDeg, -1.0f, "Positive X velocity should bank Visual child cleanly.");
            Assert.AreNotEqual(baseLocalPos.y, visual.localPosition.y);

            // Stun / Cinematic / Abort must cleanly reset Visual child back to exact -2.1875f baseline
            p2.TryApplyStun(0.5f);
            p2.Tick(0.02f);
            Assert.AreEqual(0f, p2.CurrentVisualBobOffsetY, 1e-4f);
            Assert.AreEqual(0f, p2.CurrentVisualBankAngleDeg, 1e-4f);
            Assert.AreEqual(baseLocalPos, visual.localPosition);
            Assert.AreEqual(Quaternion.identity, visual.localRotation);
            Assert.AreEqual(Vector3.one, visual.localScale);

            p2.AbortAndCleanup();
            Assert.AreEqual(baseLocalPos, visual.localPosition);
            Assert.AreEqual(Quaternion.identity, visual.localRotation);
            Assert.AreEqual(Vector3.one, visual.localScale);
        }

        private Phase2AwakeningSequence.Settings BuildAwakeningSettings(SequenceFixture fix, bool skipHeld)
        {
            SetSkipHeld(fix.Player.Input, skipHeld);
            return new Phase2AwakeningSequence.Settings
            {
                CompletedPhase = fix.Phase1,
                NextPhase = fix.Phase2,
                Phase1Controller = fix.Phase1,
                Phase2Controller = fix.Phase2,
                Phase2Data = fix.Phase2Data,
                Phase1Transform = fix.Phase1.transform,
                Phase2Transform = fix.Phase2.transform,
                Player = fix.Player.Controller,
                PlayerInput = fix.Player.Input,
                Bounds = fix.Bounds,
                LeftArenaWall = fix.LeftWall,
                RightArenaWall = fix.RightWall,
                LockBossDoor = () => fix.Encounter.LockBossDoor(),
                BossHealthBarHud = fix.BossHud,
                BossTitleCanvasGroup = fix.TitleGroup,
                Letterbox = fix.Letterbox,
                ScreenFlashOverlay = fix.Flash,
                CameraFollow = fix.CameraFollow,
                HitStop = fix.HitStop,
                SkyRig = fix.SkyRig,
                SfxSource = fix.SfxSource,
                VoSource = fix.VoSource,
                BossCoreLight = fix.CoreLight,
                WaitUnscaled = (_, _) => BossUnscaledWait.Completed(),
                UnscaledDeltaTimeProvider = () => 0.1f
            };
        }

        private SequenceFixture CreateFixture()
        {
            var container = new GameObject("Fixture");
            container.transform.SetParent(_root.transform);

            var data1 = ScriptableObject.CreateInstance<BossDeathData>();
            _created.Add(data1);
            var data2 = ScriptableObject.CreateInstance<BossDeathPhase2Data>();
            _created.Add(data2);

            var boundsGo = new GameObject("Bounds");
            boundsGo.transform.SetParent(container.transform);
            var bounds = boundsGo.AddComponent<DeathArenaBounds>();
            bounds.ConfigureFallbackBounds(-12.75f, 12.75f, 0f, 15f);

            var player = BossDeathPlayerTestHarness.Create(container.transform, new Vector2(12.2f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");

            var p1Go = new GameObject("BossPhase1");
            p1Go.transform.SetParent(container.transform);
            p1Go.layer = BossDeathPlayerTestHarness.EnemyLayer;
            p1Go.AddComponent<Health>();
            p1Go.AddComponent<BoxCollider2D>();
            var p1Vis = new GameObject("Visual");
            p1Vis.transform.SetParent(p1Go.transform, false);
            p1Vis.AddComponent<SpriteRenderer>();
            p1Vis.AddComponent<Animator>();
            var p1 = p1Go.AddComponent<DeathBossController>();
            p1.AutoStepInUnityLifecycle = false;
            p1.DefeatSequenceRunner = _ => BossUnscaledWait.Completed();
            p1.InitializeForTests(data1, bounds, player.Controller);

            var p2Go = new GameObject("BossPhase2");
            p2Go.transform.SetParent(container.transform);
            p2Go.layer = BossDeathPlayerTestHarness.EnemyLayer;
            p2Go.AddComponent<Health>();
            p2Go.AddComponent<BoxCollider2D>();
            var p2Vis = new GameObject("Visual");
            p2Vis.transform.SetParent(p2Go.transform, false);
            p2Vis.AddComponent<SpriteRenderer>();
            p2Vis.AddComponent<Animator>();
            var coreGo = new GameObject("BossCoreLight");
            coreGo.transform.SetParent(p2Go.transform, false);
            var coreLight = coreGo.AddComponent<Light2D>();
            var p2 = p2Go.AddComponent<DeathPhase2Controller>();
            p2.AutoStepInUnityLifecycle = false;
            p2.InitializeForTests(data2, bounds, player.Controller, new SeededGameRandom(42u));

            var camGo = new GameObject("Cam", typeof(Camera), typeof(CameraFollow2D));
            camGo.transform.SetParent(container.transform);
            var cam = camGo.GetComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 7f;
            var camFollow = camGo.GetComponent<CameraFollow2D>();

            var hitStopGo = new GameObject("HitStop");
            hitStopGo.transform.SetParent(container.transform);
            var hitStop = hitStopGo.AddComponent<HitStop>();

            var leftWall = CreateWall(container.transform, "LeftWall");
            var rightWall = CreateWall(container.transform, "RightWall");
            var doorWall = CreateWall(container.transform, "DoorWall");

            var exitGo = new GameObject("DAExit", typeof(BoxCollider2D), typeof(LevelExitTrigger));
            exitGo.transform.SetParent(container.transform);
            var exitTrigger = exitGo.GetComponent<LevelExitTrigger>();

            var ambushGo = new GameObject("Ambush", typeof(BoxCollider2D));
            ambushGo.transform.SetParent(container.transform);
            ambushGo.transform.position = new Vector3(11.25f, 7.5f, 0f);
            var ambushCol = ambushGo.GetComponent<BoxCollider2D>();
            ambushCol.size = new Vector2(2.5f, 15f);
            ambushCol.isTrigger = true;

            var hudGo = new GameObject("BossHud", typeof(CanvasGroup), typeof(BossHealthBarHud));
            hudGo.transform.SetParent(container.transform);
            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(hudGo.transform, false);
            var trailGo = new GameObject("Trail", typeof(RectTransform), typeof(Image));
            trailGo.transform.SetParent(hudGo.transform, false);
            var bossHud = hudGo.GetComponent<BossHealthBarHud>();
            bossHud.Configure(hudGo.GetComponent<CanvasGroup>(), fillGo.GetComponent<RectTransform>(), trailGo.GetComponent<RectTransform>(), null);

            var titleGo = new GameObject("TitleCard", typeof(CanvasGroup));
            titleGo.transform.SetParent(container.transform);
            var mainTextGo = new GameObject("TitleText", typeof(RectTransform), typeof(Text));
            mainTextGo.transform.SetParent(titleGo.transform, false);
            var subTextGo = new GameObject("SubtitleText", typeof(RectTransform), typeof(Text));
            subTextGo.transform.SetParent(titleGo.transform, false);

            var lbGo = new GameObject("Letterbox", typeof(BossCinematicLetterboxOverlay));
            lbGo.transform.SetParent(container.transform);
            var lb = lbGo.GetComponent<BossCinematicLetterboxOverlay>();

            var flashGo = new GameObject("Flash", typeof(Image), typeof(CanvasGroup), typeof(BossScreenFlashOverlay));
            flashGo.transform.SetParent(container.transform);
            var flash = flashGo.GetComponent<BossScreenFlashOverlay>();
            flash.Configure(flashGo.GetComponent<Image>(), flashGo.GetComponent<CanvasGroup>());

            var skyGo = new GameObject("SkyRig", typeof(DeathArenaSkyRig));
            skyGo.transform.SetParent(container.transform);
            var skyRig = skyGo.GetComponent<DeathArenaSkyRig>();

            var shadowGo = new GameObject("Shadow", typeof(SpriteRenderer), typeof(BossArenaContactShadow));
            shadowGo.transform.SetParent(container.transform);
            var shadow = shadowGo.GetComponent<BossArenaContactShadow>();
            shadow.Configure(p2.transform, shadowGo.GetComponent<SpriteRenderer>(), 0f, 3.75f, true, 0f, Vector2.one, 0.6f, 0.14f, 6f, Color.black);
            shadow.SetPhase2Source(p2);

            var audioGo = new GameObject("Audio");
            audioGo.transform.SetParent(container.transform);
            var sfxSrc = audioGo.AddComponent<AudioSource>();
            var voSrc = audioGo.AddComponent<AudioSource>();
            var introSrc = audioGo.AddComponent<AudioSource>();
            var loopSrc = audioGo.AddComponent<AudioSource>();
            var overSrc = audioGo.AddComponent<AudioSource>();

            var encGo = new GameObject("Encounter", typeof(BossEncounterController));
            encGo.transform.SetParent(container.transform);
            var encounter = encGo.GetComponent<BossEncounterController>();
            encounter.Configure(
                runSession: null,
                player: player.Controller,
                bounds: bounds,
                bossHealthBarHud: bossHud,
                flashOverlay: flash,
                cameraFollow: camFollow,
                hitStop: hitStop,
                leftArenaWall: leftWall,
                rightArenaWall: rightWall,
                bossDoorWall: doorWall,
                bossDoorCollider: doorWall.WallCollider,
                exitTrigger: exitTrigger,
                bossTitleCanvasGroup: titleGo.GetComponent<CanvasGroup>(),
                data: data1,
                playerInput: player.Input,
                musicIntroSource: introSrc,
                musicLoopSource: loopSrc,
                sfxSource: sfxSrc,
                cinematicLetterbox: lb,
                phaseHandoffMode: EncounterPhaseHandoffMode.FakeVictoryExitAmbush,
                phase2AmbushTrigger: ambushCol,
                musicOverdriveSource: overSrc,
                voSource: voSrc,
                skyRig: skyRig,
                phase2Data: data2);

            return new SequenceFixture
            {
                Encounter = encounter,
                Phase1 = p1,
                Phase2 = p2,
                Phase2Data = data2,
                Player = player,
                Bounds = bounds,
                LeftWall = leftWall,
                RightWall = rightWall,
                ExitTrigger = exitTrigger,
                BossHud = bossHud,
                TitleGroup = titleGo.GetComponent<CanvasGroup>(),
                TitleMain = mainTextGo.GetComponent<Text>(),
                TitleSub = subTextGo.GetComponent<Text>(),
                Letterbox = lb,
                Flash = flash,
                CameraFollow = camFollow,
                HitStop = hitStop,
                SkyRig = skyRig,
                ContactShadow = shadow,
                CoreLight = coreLight,
                SfxSource = sfxSrc,
                VoSource = voSrc
            };
        }

        private static DeathArenaWall CreateWall(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(BoxCollider2D), typeof(DeathArenaWall));
            go.transform.SetParent(parent);
            return go.GetComponent<DeathArenaWall>();
        }

        private static void SetSkipHeld(PlayerInputReader input, bool held)
        {
            if (input != null)
            {
                input.SetSkipHeldForTests(held);
            }
        }

        private static void InvokePrivateMethod(object target, string methodName)
        {
            MethodInfo m = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            m?.Invoke(target, null);
        }

        private static void ReadPngDimensions(string path, out int width, out int height)
        {
            byte[] header = new byte[24];
            using (FileStream fs = File.OpenRead(path))
            {
                int read = fs.Read(header, 0, header.Length);
                Assert.AreEqual(24, read);
            }

            width = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
            height = (header[20] << 24) | (header[21] << 16) | (header[22] << 8) | header[23];
        }

        private sealed class SequenceFixture
        {
            public BossEncounterController Encounter;
            public DeathBossController Phase1;
            public DeathPhase2Controller Phase2;
            public BossDeathPhase2Data Phase2Data;
            public BossDeathPlayerTestHarness Player;
            public DeathArenaBounds Bounds;
            public DeathArenaWall LeftWall;
            public DeathArenaWall RightWall;
            public LevelExitTrigger ExitTrigger;
            public BossHealthBarHud BossHud;
            public CanvasGroup TitleGroup;
            public Text TitleMain;
            public Text TitleSub;
            public BossCinematicLetterboxOverlay Letterbox;
            public BossScreenFlashOverlay Flash;
            public CameraFollow2D CameraFollow;
            public HitStop HitStop;
            public DeathArenaSkyRig SkyRig;
            public BossArenaContactShadow ContactShadow;
            public Light2D CoreLight;
            public AudioSource SfxSource;
            public AudioSource VoSource;
        }
    }
}
