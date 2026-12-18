using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Core.Audio;
using DeadCells.Enemies;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.Player.StateMachine;
using DeadCells.Player.StateMachine.States;
using DeadCells.RunFlow;
using DeadCells.Tools.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DeadCells.Core.Tests
{
    /// <summary>
    /// Wave 4 Playtest Remediation EditMode regression suite covering:
    /// 1) BeheadedHeadTrackTable &amp; PlayerFlameHead Roll / Carry / Spawn visibility invariants,
    /// 2) Carry_00..11 Linear Point NoMip Uncompressed import lock,
    /// 3) ScrollUpgradeMenu single-selection invariant across hover/selection,
    /// 4) True 3-color Scroll balance (HP curves, live Survival DR &amp; Recovery, zero fake Survival damage claim),
    /// 5) Dead Cells UI Chrome resources, 9-slice borders, AudioCaptionToast clearance &amp; zero banned fonts,
    /// 6) Zero legacy [E/△/Y] prompts, Stage 1 Shrine reward readout &amp; mushroom de-clipping, Stage 2 LevelExitTrigger explicit Interact guards,
    /// 7) MobFleshSwapLit2D magenta despill + Shield violet remap + warm amber-gold enemy telegraph glow,
    /// 8) Stage 2 Ossuary rebuild (zero legacy Gothic props, normal-mapped 1:1 24-PPU props, non-pink mist, zero same-order collisions).
    /// </summary>
    public sealed class Wave4PlaytestRemediationTests
    {
        private const string Stage1ScenePath = "Assets/_Project/Scenes/NhaGiamGiengChuong.unity";
        private const string Stage2ScenePath = "Assets/_Project/Scenes/Main_Level.unity";
        private const string PlayerPrefabPath = "Assets/_Project/Features/Player/Prefabs/Player.prefab";
        private const string RollingSpritePath = "Assets/_Project/Art/Characters/Player/Sprites/rolling_02.png";
        private const string CarrySpritePrefix = "Assets/_Project/Art/VFX/ReferenceFeedback/Carry_";
        private const string MobFleshSwapShaderPath = "Assets/_Project/Art/Shaders/MobFleshSwapLit2D.shader";
        private const string MobFleshSwapShaderName = "DeadCells/MobFleshSwapLit2D";
        private const string EnemyShieldAssetPath = "Assets/_Project/Features/Enemies/Data/Enemy_Shield.asset";
        private const string EnemyArcherAssetPath = "Assets/_Project/Features/Enemies/Data/Enemy_Archer.asset";
        private const string GroundMistGothicMatPath = "Assets/_Project/Art/Materials/Environment/Mat_GroundMist_Gothic.mat";

        private GameObject _root;
        private string _savedScenePath;
        private bool _openedScene;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("__Wave4RemediationTestRoot");
            MenuPauseState.ResetOnSingleSceneLoad();
            Wallet.Reset();
            InputPromptGlyphProvider.ResetForDomainReload();
            PlayerFlameHead.ClearExternalPoseOverride(null);
        }

        [TearDown]
        public void TearDown()
        {
            PlayerFlameHead.ClearExternalPoseOverride(null);
            MenuPauseState.ResetOnSingleSceneLoad();
            Wallet.Reset();
            InputPromptGlyphProvider.ResetForDomainReload();
            RunSession.ClearContinuation();

            typeof(DarkFantasyHud)
                .GetMethod("ResetStatics", BindingFlags.Static | BindingFlags.NonPublic)
                ?.Invoke(null, null);

            if (_root != null)
                Object.DestroyImmediate(_root);

            if (_openedScene)
            {
                if (!string.IsNullOrEmpty(_savedScenePath) && File.Exists(_savedScenePath))
                    EditorSceneManager.OpenScene(_savedScenePath, OpenSceneMode.Single);
                else
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

                _openedScene = false;
                _savedScenePath = null;
            }
        }

        // ==================== 1. BeheadedHeadTracks & PlayerFlameHead ====================

        [Test]
        public void BeheadedHeadTracks_LoadsOver1000Entries_ExactSpotChecksAndNegativeControls()
        {
            Assert.GreaterOrEqual(BeheadedHeadTrackTable.FrameCount, 1000,
                $"BeheadedHeadTracks must load >= 1000 tracked frames, found {BeheadedHeadTrackTable.FrameCount}.");
            Assert.Greater(BeheadedHeadTrackTable.PrefixCount, 0,
                "BeheadedHeadTracks must expose prefix fallback entries.");

            var spotChecks = new (string key, bool expectedBehindBody)[]
            {
                ("idle_00", false),
                ("atkBackStabberA_04", true),
                ("atkSaberA_05", false),
                ("rollStart_01", true),
                ("rolling_02", true),
                ("stun_03", false),
                ("Carry_05", false),
            };

            for (int i = 0; i < spotChecks.Length; i++)
            {
                var check = spotChecks[i];
                Assert.IsTrue(BeheadedHeadTrackTable.TryGetSample(check.key, out HeadTrackSample sample),
                    $"BeheadedHeadTrackTable must resolve exact frame '{check.key}'.");
                Assert.AreEqual(check.expectedBehindBody, sample.BehindBody,
                    $"Unexpected BehindBody flag on '{check.key}'.");
                Assert.Greater(sample.LocalOffset.y, 0.25f,
                    $"Head anchor Y on '{check.key}' ({sample.LocalOffset.y:F4}) must sit above feet.");
                Assert.Less(sample.LocalOffset.y, 2.5f,
                    $"Head anchor Y on '{check.key}' ({sample.LocalOffset.y:F4}) must remain on hero body.");
            }

            // Negative controls: headless rebirth / null / unknown keys must never resolve.
            Assert.IsFalse(BeheadedHeadTrackTable.TryGetSample((string)null, out _));
            Assert.IsFalse(BeheadedHeadTrackTable.TryGetSample(string.Empty, out _));
            Assert.IsFalse(BeheadedHeadTrackTable.TryGetSample("rebirthHeadless_00", out _),
                "rebirthHeadless_00 must be excluded from head tracking.");
            Assert.IsFalse(BeheadedHeadTrackTable.TryGetSample("spawnHead_00", out _),
                "spawnHead_00 must be excluded from head tracking.");
            Assert.IsFalse(BeheadedHeadTrackTable.TryGetSample("nonexistent_wave4_pose_99", out _));
        }

        [Test]
        public void PlayerFlameHead_VisibleDuringRollAndCarryOverride_HiddenDuringSpawnState()
        {
            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            Assert.IsNotNull(playerPrefab, $"Missing Player prefab at '{PlayerPrefabPath}'.");

            Sprite rollingSprite = AssetDatabase.LoadAssetAtPath<Sprite>(RollingSpritePath);
            Sprite carrySprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{CarrySpritePrefix}05.png");
            Assert.IsNotNull(rollingSprite, $"Missing sprite '{RollingSpritePath}'.");
            Assert.IsNotNull(carrySprite, $"Missing sprite '{CarrySpritePrefix}05.png'.");

            GameObject playerGo = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            playerGo.transform.SetParent(_root.transform, false);

            var controller = playerGo.GetComponent<PlayerController>();
            var health = playerGo.GetComponent<Health>();
            var input = playerGo.GetComponent<PlayerInputReader>();
            var flameHead = playerGo.GetComponent<PlayerFlameHead>();
            var spawnHead = playerGo.GetComponentInChildren<PlayerSpawnHead>(true);

            Assert.IsNotNull(controller);
            Assert.IsNotNull(health);
            Assert.IsNotNull(input);
            Assert.IsNotNull(flameHead);

            InvokePrivateMethod(health, "Awake");
            InvokePrivateMethod(input, "Awake");
            InvokePrivateMethod(controller, "Awake");
            InvokePrivateMethod(flameHead, "Awake");
            InvokePrivateMethod(flameHead, "OnEnable");

            var machine = GetPrivateField<PlayerStateMachine>(controller, "_machine");
            Assert.IsNotNull(machine);
            var visualSr = GetPrivateField<SpriteRenderer>(flameHead, "_visual");
            Assert.IsNotNull(visualSr);
            if (spawnHead != null && spawnHead.Renderer != null)
                spawnHead.Renderer.enabled = false;

            try
            {
                // 1. Positive control: PlayerRollState keeps FlameHead visible & tracks behindBody on rolling_02.
                machine.ForceChangeState(machine.Roll);
                Assert.IsInstanceOf<PlayerRollState>(controller.CurrentState);
                visualSr.enabled = true;
                visualSr.sprite = rollingSprite;
                InvokePrivateMethod(flameHead, "RefreshRig", 0.016f);

                Assert.IsTrue(flameHead.IsFlameVisible,
                    "PlayerFlameHead must remain visible during PlayerRollState.");
                Assert.AreEqual("rolling_02", flameHead.CurrentTrackedSpriteName);
                Assert.IsTrue(flameHead.IsHeadBehindBody,
                    "rolling_02 head bone must sort behind body (behindBody == true).");

                // 2. Negative control: PlayerSpawnState hides FlameHead unconditionally.
                machine.ForceChangeState(machine.Spawn);
                Assert.IsInstanceOf<PlayerSpawnState>(controller.CurrentState);
                InvokePrivateMethod(flameHead, "RefreshRig", 0.016f);
                Assert.IsFalse(flameHead.IsFlameVisible,
                    "PlayerFlameHead must stay hidden during PlayerSpawnState.");

                // 3. Positive control: External Scroll Carry pose override keeps FlameHead visible even while default Visual is hidden.
                machine.ForceChangeState(machine.Idle);
                visualSr.enabled = false;
                var carryGo = new GameObject("CarryPoseOverride", typeof(SpriteRenderer));
                carryGo.transform.SetParent(_root.transform, false);
                var carrySr = carryGo.GetComponent<SpriteRenderer>();
                carrySr.sprite = carrySprite;
                carrySr.enabled = true;

                PlayerFlameHead.SetExternalPoseOverride(carrySr);
                InvokePrivateMethod(flameHead, "RefreshRig", 0.016f);
                Assert.IsTrue(flameHead.IsFlameVisible,
                    "PlayerFlameHead must stay visible during Scroll Carry external pose override.");
                Assert.AreEqual("Carry_05", flameHead.CurrentTrackedSpriteName);

                // 4. Negative control: Clearing external pose override while Visual stays disabled hides FlameHead cleanly.
                PlayerFlameHead.ClearExternalPoseOverride(carrySr);
                InvokePrivateMethod(flameHead, "RefreshRig", 0.016f);
                Assert.IsFalse(flameHead.IsFlameVisible,
                    "Clearing external pose override while default Visual is hidden must hide FlameHead.");
            }
            finally
            {
                PlayerFlameHead.ClearExternalPoseOverride(null);
                InvokePrivateMethod(flameHead, "OnDisable");
            }
        }

        // ==================== 2. Carry_00..11 Linear Uncompressed Import Lock ====================

        [Test]
        public void CarrySprites_All12ImportLinearPointNoMipUncompressed_PreventingBluePaletteCorruption()
        {
            for (int i = 0; i < 12; i++)
            {
                string path = $"{CarrySpritePrefix}{i:00}.png";
                Assert.IsTrue(File.Exists(path), $"Missing Carry sprite at '{path}'.");

                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                Assert.IsNotNull(importer, $"Missing TextureImporter for '{path}'.");
                Assert.IsFalse(importer.sRGBTexture,
                    $"'{path}' MUST import Linear (sRGBTexture == false) to preserve palette indices.");
                Assert.AreEqual(FilterMode.Point, importer.filterMode,
                    $"'{path}' must use FilterMode.Point.");
                Assert.IsFalse(importer.mipmapEnabled,
                    $"'{path}' must disable mipmaps (mipmapEnabled == false).");
                Assert.AreEqual(TextureImporterCompression.Uncompressed, importer.textureCompression,
                    $"'{path}' default compression must be Uncompressed RGBA32.");

                TextureImporterPlatformSettings standalone = importer.GetPlatformTextureSettings("Standalone");
                if (standalone.overridden)
                {
                    Assert.AreEqual(TextureImporterCompression.Uncompressed, standalone.textureCompression,
                        $"'{path}' Standalone override must stay Uncompressed (never BC7).");
                }
            }
        }

        // ==================== 3. ScrollUpgradeMenu Single-Selection Invariant ====================

        [Test]
        public void ScrollUpgradeMenu_HoveringSurvivalWhileBrutalitySelected_MaintainsSingleSelectionInvariant()
        {
            EventSystem previousEventSystem = EventSystem.current;
            EventSystem eventSystem = null;
            try
            {
                var esGo = new GameObject("Wave4ScrollEventSystem");
                esGo.transform.SetParent(_root.transform, false);
                eventSystem = esGo.AddComponent<EventSystem>();
                InvokePrivateMethod(eventSystem, "OnEnable");
                EventSystem.current = eventSystem;

                var health = _root.AddComponent<Health>();
                health.Initialize(100, 0f);
                var stats = new PlayerRunStats(health);

                var menuGo = new GameObject("ScrollMenuRoot", typeof(RectTransform));
                menuGo.transform.SetParent(_root.transform, false);
                var menu = menuGo.AddComponent<ScrollUpgradeMenu>();

                StatUpgradeOption brutalityOpt = CreateScrollOptionCard(menuGo.transform, "Brutality", CombatStat.Brutality, menu);
                StatUpgradeOption tacticsOpt = CreateScrollOptionCard(menuGo.transform, "Tactics", CombatStat.Tactics, menu);
                StatUpgradeOption survivalOpt = CreateScrollOptionCard(menuGo.transform, "Survival", CombatStat.Survival, menu);

                SetPrivateField(menu, "_options", new[] { brutalityOpt, tacticsOpt, survivalOpt });

                brutalityOpt.RenderPreview(stats, 100, 100);
                tacticsOpt.RenderPreview(stats, 100, 100);
                survivalOpt.RenderPreview(stats, 100, 100);

                // Initial selection on Brutality -> strictly 1 active card.
                menu.SelectOption(brutalityOpt);
                Assert.AreEqual(1, menu.SelectedVisualCount, "Initial Brutality selection must yield SelectedVisualCount == 1.");
                Assert.AreSame(brutalityOpt, menu.ActiveOption);
                Assert.IsTrue(brutalityOpt.IsFocusBadgeVisible);
                Assert.IsFalse(tacticsOpt.IsFocusBadgeVisible);
                Assert.IsFalse(survivalOpt.IsFocusBadgeVisible);

                // Hovering Survival via pointer must sync EventSystem & clear Brutality focus completely.
                survivalOpt.OnPointerEnter(new PointerEventData(eventSystem));

                Assert.AreEqual(1, menu.SelectedVisualCount,
                    "Hovering Survival while Brutality was selected must keep SelectedVisualCount == 1 (never 2!).");
                Assert.AreSame(survivalOpt, menu.ActiveOption);
                Assert.IsFalse(brutalityOpt.IsSelected, "Brutality.IsSelected must be false after hovering Survival.");
                Assert.IsFalse(brutalityOpt.IsFocusBadgeVisible, "Brutality.IsFocusBadgeVisible must be false.");
                Assert.IsFalse(tacticsOpt.IsFocusBadgeVisible, "Tactics.IsFocusBadgeVisible must be false.");
                Assert.IsTrue(survivalOpt.IsSelected, "Survival.IsSelected must be true after pointer hover.");
                Assert.IsTrue(survivalOpt.IsFocusBadgeVisible, "Survival.IsFocusBadgeVisible must be true.");
                Assert.AreSame(survivalOpt.Button.gameObject, eventSystem.currentSelectedGameObject,
                    "EventSystem currentSelectedGameObject must synchronize with hovered Survival card.");

                // Pointer exit must preserve single EventSystem-owned highlight without spawning duplicates.
                survivalOpt.OnPointerExit(new PointerEventData(eventSystem));
                Assert.AreEqual(1, menu.SelectedVisualCount);
                Assert.IsTrue(survivalOpt.IsFocusBadgeVisible);
                Assert.IsFalse(brutalityOpt.IsFocusBadgeVisible);
            }
            finally
            {
                if (eventSystem != null)
                    InvokePrivateMethod(eventSystem, "OnDisable");
                if (previousEventSystem != null)
                    EventSystem.current = previousEventSystem;
            }
        }

        // ==================== 4. True 3-Color Scroll Balance ====================

        [Test]
        public void True3ColorScrollBalance_DistinctHpCurvesLiveSurvivalDrAndRecovery_ZeroFakeSurvivalDamageClaim()
        {
            var baseHealthGo = new GameObject("BaseControlHealth");
            baseHealthGo.transform.SetParent(_root.transform, false);
            var baseHealth = baseHealthGo.AddComponent<Health>();
            baseHealth.Initialize(100, 0f);
            baseHealth.RallyEnabled = true;

            var survivalHealthGo = new GameObject("SurvivalHealth");
            survivalHealthGo.transform.SetParent(_root.transform, false);
            var survivalHealth = survivalHealthGo.AddComponent<Health>();
            survivalHealth.Initialize(100, 0f);
            survivalHealth.RallyEnabled = true;

            var stats = new PlayerRunStats(survivalHealth);

            // 1. Distinct L1 -> L2 HP curves: Survival (+75% -> 175) > Brutality (+55% -> 155) > Tactics (+38% -> 138).
            int survivalHp = stats.PreviewMaxHealth(CombatStat.Survival);
            int brutalityHp = stats.PreviewMaxHealth(CombatStat.Brutality);
            int tacticsHp = stats.PreviewMaxHealth(CombatStat.Tactics);

            Assert.AreEqual(175, survivalHp, "Survival L1->L2 must grant +75% Max HP (100 -> 175).");
            Assert.AreEqual(155, brutalityHp, "Brutality L1->L2 must grant +55% Max HP (100 -> 155).");
            Assert.AreEqual(138, tacticsHp, "Tactics L1->L2 must grant +38% Max HP (100 -> 138).");
            Assert.Greater(survivalHp, brutalityHp);
            Assert.Greater(brutalityHp, tacticsHp);
            Assert.Greater(tacticsHp, 100);

            // Negative controls at L1 (0 invested): zero DR, 1.0x recovery, 1.0x Tactics tempo.
            Assert.AreEqual(0f, stats.SurvivalDamageReduction, 1e-5f);
            Assert.AreEqual(0f, stats.SurvivalRecoveryBonus, 1e-5f);
            Assert.AreEqual(1f, stats.SurvivalRecoveryMultiplier, 1e-5f);
            Assert.AreEqual(0f, stats.TacticsTempoBonus, 1e-5f);
            Assert.AreEqual(1f, stats.TacticsDrawSpeedMultiplier, 1e-5f);
            Assert.AreEqual(0f, survivalHealth.DamageReduction, 1e-5f);
            Assert.AreEqual(1f, survivalHealth.RallyHealMultiplier, 1e-5f);

            // 2. Survival card text contains ZERO false damage boost claims (no +15% / SÁT THƯƠNG KIẾM / CUNG).
            var cardHost = new GameObject("ScrollPreviewHost", typeof(RectTransform));
            cardHost.transform.SetParent(_root.transform, false);
            StatUpgradeOption brutCard = CreateScrollOptionCard(cardHost.transform, "Brutality", CombatStat.Brutality, null);
            StatUpgradeOption tactCard = CreateScrollOptionCard(cardHost.transform, "Tactics", CombatStat.Tactics, null);
            StatUpgradeOption survCard = CreateScrollOptionCard(cardHost.transform, "Survival", CombatStat.Survival, null);

            brutCard.RenderPreview(stats, 100, 100);
            tactCard.RenderPreview(stats, 100, 100);
            survCard.RenderPreview(stats, 100, 100);

            string brutText = GetPrivateField<Text>(brutCard, "_preview").text;
            string tactText = GetPrivateField<Text>(tactCard, "_preview").text;
            string survText = GetPrivateField<Text>(survCard, "_preview").text;

            StringAssert.Contains("SÁT THƯƠNG KIẾM", brutText);
            StringAssert.Contains("+15%", brutText);
            StringAssert.Contains("SÁT THƯƠNG CUNG", tactText);
            StringAssert.Contains("NHỊP BẮN CUNG", tactText);
            StringAssert.Contains("GIẢM SÁT THƯƠNG", survText);
            StringAssert.Contains("HỒI MÁU & RALLY", survText);
            StringAssert.DoesNotContain("+15%", survText, "Survival card must NEVER claim a false +15% damage boost.");
            StringAssert.DoesNotContain("SÁT THƯƠNG KIẾM", survText);
            StringAssert.DoesNotContain("SÁT THƯƠNG CUNG", survText);

            // 3. Invest 2 Survival + 2 Tactics -> verify live DR in Health.TakeDamage, live Rally & Flask recovery boost, and Tactics tempo.
            stats.RestoreProgress(new PlayerRunStats.Progress(brutality: 0, tactics: 2, survival: 2, currentHealth: 200));
            Assert.AreEqual(0.12f, stats.SurvivalDamageReduction, 1e-4f, "2 Survival scrolls must yield 12% Damage Reduction.");
            Assert.AreEqual(0.40f, stats.SurvivalRecoveryBonus, 1e-4f, "2 Survival scrolls must yield +40% Recovery Bonus.");
            Assert.AreEqual(0.16f, stats.TacticsTempoBonus, 1e-4f, "2 Tactics scrolls must yield -16% Bow Tempo.");
            Assert.AreEqual(0.84f, stats.TacticsDrawSpeedMultiplier, 1e-4f);
            Assert.AreEqual(0.12f, survivalHealth.DamageReduction, 1e-4f, "PlayerRunStats must sync Survival DR onto Health.");
            Assert.AreEqual(1.40f, survivalHealth.RallyHealMultiplier, 1e-4f, "PlayerRunStats must sync Survival Recovery onto Health.");

            // Live TakeDamage comparison (base 0% DR vs Survival 12% DR on 100 raw damage).
            baseHealth.RestoreLivingHealth(300, 300);
            survivalHealth.RestoreLivingHealth(300, 300);
            Assert.IsTrue(baseHealth.TakeDamage(new DamageInfo(100, -1, 0f, 0f, false, _root)));
            Assert.IsTrue(survivalHealth.TakeDamage(new DamageInfo(100, -1, 0f, 0f, false, _root)));
            Assert.AreEqual(200, baseHealth.Current, "0% DR control must lose exact 100 HP.");
            Assert.AreEqual(212, survivalHealth.Current, "12% Survival DR must reduce 100 damage to 88 (300 -> 212).");

            // Live Rally recovery boost comparison (1.40x vs 1.00x on identical 20-damage hit).
            int baseRallyHealed = baseHealth.RecoverRallyFromHit(20, isCritical: false);
            int survivalRallyHealed = survivalHealth.RecoverRallyFromHit(20, isCritical: false);
            Assert.AreEqual(20, baseRallyHealed);
            Assert.AreEqual(28, survivalRallyHealed, "1.40x Survival Rally multiplier must boost 20 rally heal to 28.");
            Assert.Greater(survivalRallyHealed, baseRallyHealed);

            // Live Flask recovery & drink speed boost via PlayerFlaskInventory.
            var flasks = new PlayerFlaskInventory(survivalHealth);
            Assert.AreEqual(100, flasks.CalculateHealAmount(100));
            Assert.AreEqual(PlayerFlaskInventory.DrinkDurationSeconds, flasks.EffectiveDrinkDurationSeconds, 1e-5f);

            flasks.SetHealMultiplier(stats.SurvivalRecoveryMultiplier);
            Assert.AreEqual(140, flasks.CalculateHealAmount(100),
                "1.40x Survival Recovery must boost PlayerFlaskInventory.CalculateHealAmount (100 -> 140).");
            Assert.Less(flasks.EffectiveDrinkDurationSeconds, PlayerFlaskInventory.DrinkDurationSeconds,
                "Survival Recovery multiplier must shorten EffectiveDrinkDurationSeconds.");
        }

        // ==================== 5. Dead Cells UI Chrome, HUD Toast Clearance & Fonts ====================

        [Test]
        public void DeadCellsUiChromeAndHud_SpritesAndNineSliceBordersLoad_ToastClearsControlsHint_AndZeroBannedFonts()
        {
            GothicUiChrome.ResetStaticCache();
            try
            {
                string[] nineSliceFrames =
                {
                    "dc_box_main",
                    "dc_box_info",
                    "dc_box_line",
                    "dc_box_hud",
                    "dc_box_select",
                    "dc_box_select_tint",
                    "dc_frame_bg",
                    "dc_box_collector",
                    "dc_box_validation",
                };

                for (int i = 0; i < nineSliceFrames.Length; i++)
                {
                    string name = nineSliceFrames[i];
                    Sprite sp = Resources.Load<Sprite>(GothicUiChrome.DeadCellsUiResourcePrefix + name);
                    Assert.IsNotNull(sp, $"Failed Resources.Load<Sprite>(\"DeadCellsUi/{name}\").");
                    Assert.Greater(sp.border.x, 0f, $"9-slice '{name}' left border must be > 0.");
                    Assert.Greater(sp.border.y, 0f, $"9-slice '{name}' bottom border must be > 0.");
                    Assert.Greater(sp.border.z, 0f, $"9-slice '{name}' right border must be > 0.");
                    Assert.Greater(sp.border.w, 0f, $"9-slice '{name}' top border must be > 0.");
                }

                string[] iconAndVfxSprites =
                {
                    "dc_select_leftright_tint",
                    "dc_icon_brutality",
                    "dc_icon_tactics",
                    "dc_icon_survival",
                    "dc_scroll_up_bg",
                    "dc_fx_fire_00",
                };
                for (int i = 0; i < iconAndVfxSprites.Length; i++)
                {
                    Sprite sp = Resources.Load<Sprite>(GothicUiChrome.DeadCellsUiResourcePrefix + iconAndVfxSprites[i]);
                    Assert.IsNotNull(sp, $"Failed Resources.Load<Sprite>(\"DeadCellsUi/{iconAndVfxSprites[i]}\").");
                }

                // Verify DarkFantasyHud AudioCaptionToast clears ControlsHintBadge by >= 48px and uses zero banned fonts.
                var canvasGo = new GameObject("PlayerHUD_Wave4ToastTest", typeof(RectTransform), typeof(Canvas));
                canvasGo.transform.SetParent(_root.transform, false);

                var healthRoot = new GameObject("Health", typeof(RectTransform));
                healthRoot.transform.SetParent(canvasGo.transform, false);
                var trackGo = new GameObject("Track", typeof(RectTransform), typeof(Image));
                trackGo.transform.SetParent(healthRoot.transform, false);
                var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
                fillGo.transform.SetParent(trackGo.transform, false);
                var valueGo = new GameObject("Value", typeof(RectTransform), typeof(Text));
                valueGo.transform.SetParent(healthRoot.transform, false);

                var healthView = healthRoot.AddComponent<HealthBarView>();
                SetPrivateField(healthView, "_fill", fillGo.GetComponent<RectTransform>());
                SetPrivateField(healthView, "_value", valueGo.GetComponent<Text>());

                var hudGo = new GameObject("DarkFantasyHud_Wave4ToastTest");
                hudGo.transform.SetParent(_root.transform, false);
                var hud = hudGo.AddComponent<DarkFantasyHud>();
                InvokePrivateMethod(hud, "Start");

                var controlsHintRect = canvasGo.transform.Find("ControlsHintBadge") as RectTransform;
                Assert.IsNotNull(controlsHintRect, "DarkFantasyHud.Start must create/style ControlsHintBadge.");
                Assert.IsNotNull(hud.AudioCaptionToastRoot, "DarkFantasyHud.Start must create AudioCaptionToast.");
                var toastRect = hud.AudioCaptionToastRoot.transform as RectTransform;
                Assert.IsNotNull(toastRect);

                float controlsTop = controlsHintRect.anchoredPosition.y + controlsHintRect.sizeDelta.y;
                float toastBottom = toastRect.anchoredPosition.y;
                float clearancePx = toastBottom - controlsTop;
                Assert.GreaterOrEqual(clearancePx, 48f,
                    $"AudioCaptionToast bottom ({toastBottom:F1}) must clear ControlsHintBadge top ({controlsTop:F1}) by >= 48px, got {clearancePx:F1}px.");

                AssertNotBannedFont(GothicUiChrome.ResolveDisplayFont(), "GothicUiChrome.ResolveDisplayFont");
                AssertNotBannedFont(GothicUiChrome.ResolveBodyFont(), "GothicUiChrome.ResolveBodyFont");
                AssertNotBannedFont(GothicUiChrome.ResolveMonoFont(), "GothicUiChrome.ResolveMonoFont");
                foreach (Text t in canvasGo.GetComponentsInChildren<Text>(true))
                    AssertNotBannedFont(t.font, $"HUD Text '{t.name}'");
            }
            finally
            {
                GothicUiChrome.ResetStaticCache();
            }
        }

        // ==================== 6. Prompts, Shrine, Mushroom De-Clip & Stage 2 Explicit Exit ====================

        [Test]
        public void PromptsShrineMushroomAndStage2Exit_ZeroLegacyTripleBadges_AndExplicitExitGuards()
        {
            _savedScenePath = SceneManager.GetActiveScene().path;
            _openedScene = true;

            // 1. Stage 1 (NhaGiamGiengChuong.unity): zero [E/△/Y], mushroom clears shrine >= 2.0u, shrine trigger >= 3.5u & reward prompt.
            EditorSceneManager.OpenScene(Stage1ScenePath, OpenSceneMode.Single);
            AssertZeroLegacyTriplePromptBadges("NhaGiamGiengChuong.unity");

            GameObject shrineGo = GameObject.Find("I28_ReliquaryShrine_Hub");
            GameObject mushroom1Go = GameObject.Find("GlowingMushroom_1");
            Assert.IsNotNull(shrineGo, "Stage 1 missing I28_ReliquaryShrine_Hub.");
            Assert.IsNotNull(mushroom1Go, "Stage 1 missing GlowingMushroom_1.");

            float separationX = Mathf.Abs(mushroom1Go.transform.position.x - shrineGo.transform.position.x);
            Assert.GreaterOrEqual(separationX, 2.0f,
                $"Stage 1 GlowingMushroom_1 (x={mushroom1Go.transform.position.x:F2}) must clear I28_ReliquaryShrine_Hub (x={shrineGo.transform.position.x:F2}) by >= 2.0u, got {separationX:F2}u.");

            BoxCollider2D stage1ShrineBox = shrineGo.GetComponent<BoxCollider2D>();
            Assert.IsNotNull(stage1ShrineBox, "I28_ReliquaryShrine_Hub missing BoxCollider2D.");
            Assert.GreaterOrEqual(stage1ShrineBox.size.x, 3.5f,
                $"I28_ReliquaryShrine_Hub trigger width ({stage1ShrineBox.size.x:F2}) must be >= 3.5f.");

            Type shrineType = Type.GetType("DeadCells.NhaGiamGiengChuong.SanctuaryShrine, NhaGiamGiengChuong");
            Assert.IsNotNull(shrineType, "Failed to resolve DeadCells.NhaGiamGiengChuong.SanctuaryShrine.");
            Component shrineComp = shrineGo.GetComponent(shrineType);
            Assert.IsNotNull(shrineComp, "I28_ReliquaryShrine_Hub missing SanctuaryShrine component.");

            MethodInfo buildPromptText = shrineType.GetMethod("BuildPromptText", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(buildPromptText, "SanctuaryShrine.BuildPromptText missing.");
            string gemPrompt = (string)buildPromptText.Invoke(shrineComp, new object[] { 3, 0, 2 });
            string goldPrompt = (string)buildPromptText.Invoke(shrineComp, new object[] { 0, 45, 2 });
            foreach (string prompt in new[] { gemPrompt, goldPrompt })
            {
                StringAssert.Contains("+12%", prompt, "SanctuaryShrine prompt must state +12% Max HP reward.");
                StringAssert.Contains("35%", prompt, "SanctuaryShrine prompt must state 35% heal reward.");
                StringAssert.Contains("Bình máu", prompt, "SanctuaryShrine prompt must state Flask reward.");
                StringAssert.DoesNotContain("[E/△/Y]", prompt);
                StringAssert.DoesNotContain("[E / △ / Y]", prompt);
            }

            // 2. Stage 2 (Main_Level.unity): zero [E/△/Y] and wired LevelExitTrigger with explicit Interact enabled.
            EditorSceneManager.OpenScene(Stage2ScenePath, OpenSceneMode.Single);
            AssertZeroLegacyTriplePromptBadges("Main_Level.unity");
            LevelExitTrigger sceneExitTrigger = Object.FindAnyObjectByType<LevelExitTrigger>();
            Assert.IsNotNull(sceneExitTrigger, "Main_Level missing LevelExitTrigger.");
            Assert.IsTrue(sceneExitTrigger.RequireExplicitInteract,
                "Main_Level.unity Exit Door LevelExitTrigger must serialize RequireExplicitInteract == true.");

            // 3. LevelExitTrigger explicit Interact + Pause + FocusedScroll + Dead negative controls (+ default BossDeath parity).
            var testRoot = new GameObject("__Wave4ExitGuards");
            try
            {
                var playerGo = new GameObject("PlayerExitTest");
                playerGo.transform.SetParent(testRoot.transform, false);
                playerGo.layer = 7;
                var playerCol = playerGo.AddComponent<BoxCollider2D>();
                var playerHealth = playerGo.AddComponent<Health>();
                playerHealth.Initialize(100, 0f);

                var runGo = new GameObject("ExitGuardRunSession");
                runGo.transform.SetParent(testRoot.transform, false);
                var run = runGo.AddComponent<RunSession>();
                SetPrivateField(run, "_playerHealth", playerHealth);
                InvokePrivateMethod(run, "OnEnable");

                var exitGo = new GameObject("Stage2ExitDoor");
                exitGo.transform.SetParent(testRoot.transform, false);
                var exitTrigger = exitGo.AddComponent<LevelExitTrigger>();
                Assert.IsFalse(exitTrigger.RequireExplicitInteract,
                    "Synthetic default LevelExitTrigger must default RequireExplicitInteract == false for BossDeath DAExit.");
                exitTrigger.SetRequireExplicitInteract(true);
                Assert.IsTrue(exitTrigger.RequireExplicitInteract);
                exitTrigger.Configure(run);

                var onTriggerEnter = typeof(LevelExitTrigger).GetMethod("OnTriggerEnter2D", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.IsNotNull(onTriggerEnter);

                try
                {
                    // Touching exit alone must NOT complete the run.
                    onTriggerEnter.Invoke(exitTrigger, new object[] { playerCol });
                    Assert.IsTrue(exitTrigger.PlayerInside);
                    Assert.IsFalse(run.IsCompleted, "Touching LevelExitTrigger must NEVER auto-complete Stage 2.");

                    // Negative control 1: Paused blocks TryTriggerExit.
                    MenuPauseState.Acquire();
                    try
                    {
                        Assert.IsFalse(exitTrigger.TryTriggerExit(), "LevelExitTrigger must reject exit while MenuPauseState.IsPaused.");
                        Assert.IsFalse(exitTrigger.PromptVisible);
                        Assert.IsFalse(run.IsCompleted);
                    }
                    finally
                    {
                        MenuPauseState.Release();
                    }

                    // Negative control 2: Active focused PowerScrollInteraction blocks TryTriggerExit.
                    var scrollGo = new GameObject("FocusedScroll");
                    scrollGo.transform.SetParent(testRoot.transform, false);
                    var scrollPickup = scrollGo.AddComponent<PowerScrollPickup>();
                    var scrollInterGo = new GameObject("ScrollInteraction");
                    scrollInterGo.transform.SetParent(testRoot.transform, false);
                    var scrollInteraction = scrollInterGo.AddComponent<PowerScrollInteraction>();
                    SetPrivateField(scrollInteraction, "_scrolls", new[] { scrollPickup });
                    InvokePrivateMethod(scrollInteraction, "OnEnable");
                    scrollInteraction.Tick(Vector2.zero, canInteract: true, pressed: false, stats: new PlayerRunStats(playerHealth));
                    Assert.IsTrue(PowerScrollInteraction.AnyHasFocusedScroll, "Precondition: PowerScrollInteraction.AnyHasFocusedScroll == true.");

                    Assert.IsFalse(exitTrigger.TryTriggerExit(), "LevelExitTrigger must reject exit while PowerScrollInteraction.AnyHasFocusedScroll.");
                    Assert.IsFalse(exitTrigger.PromptVisible);
                    Assert.IsFalse(run.IsCompleted);

                    InvokePrivateMethod(scrollInteraction, "OnDisable");
                    Assert.IsFalse(PowerScrollInteraction.AnyHasFocusedScroll);

                    // Negative control 3: Dead player blocks TryTriggerExit.
                    Assert.IsTrue(playerHealth.TakeDamage(new DamageInfo(999, 1, 0f, 0f, false, testRoot)));
                    Assert.IsFalse(playerHealth.IsAlive);
                    Assert.IsFalse(exitTrigger.TryTriggerExit(), "LevelExitTrigger must reject exit when player is dead.");
                    Assert.IsFalse(run.IsCompleted);

                    // Positive control: Alive, unpaused, no focused scroll -> explicit TryTriggerExit succeeds!
                    var liveHealth = new GameObject("LivePlayer").AddComponent<Health>();
                    liveHealth.transform.SetParent(testRoot.transform, false);
                    liveHealth.gameObject.layer = 7;
                    var liveCol = liveHealth.gameObject.AddComponent<BoxCollider2D>();
                    liveHealth.Initialize(100, 0f);
                    var liveRun = new GameObject("LiveRun").AddComponent<RunSession>();
                    liveRun.transform.SetParent(testRoot.transform, false);
                    SetPrivateField(liveRun, "_playerHealth", liveHealth);
                    InvokePrivateMethod(liveRun, "OnEnable");
                    var liveExit = new GameObject("LiveExit").AddComponent<LevelExitTrigger>();
                    liveExit.transform.SetParent(testRoot.transform, false);
                    liveExit.SetRequireExplicitInteract(true);
                    liveExit.Configure(liveRun);

                    try
                    {
                        onTriggerEnter.Invoke(liveExit, new object[] { liveCol });
                        Assert.IsFalse(liveRun.IsCompleted);
                        Assert.IsTrue(liveExit.TryTriggerExit(), "Explicit TryTriggerExit must succeed when alive, unpaused, and unblocked.");
                        Assert.IsTrue(liveRun.IsCompleted);
                    }
                    finally
                    {
                        InvokePrivateMethod(liveRun, "OnDisable");
                    }

                    // BossDeath DAExit parity: default RequireExplicitInteract == false completes on OnTriggerEnter2D.
                    var autoHealth = new GameObject("AutoExitPlayer").AddComponent<Health>();
                    autoHealth.transform.SetParent(testRoot.transform, false);
                    autoHealth.gameObject.layer = 7;
                    var autoCol = autoHealth.gameObject.AddComponent<BoxCollider2D>();
                    autoHealth.Initialize(100, 0f);
                    var autoRun = new GameObject("AutoExitRun").AddComponent<RunSession>();
                    autoRun.transform.SetParent(testRoot.transform, false);
                    SetPrivateField(autoRun, "_playerHealth", autoHealth);
                    InvokePrivateMethod(autoRun, "OnEnable");
                    var autoExit = new GameObject("AutoExitDoor").AddComponent<LevelExitTrigger>();
                    autoExit.transform.SetParent(testRoot.transform, false);
                    autoExit.Configure(autoRun);
                    try
                    {
                        Assert.IsFalse(autoExit.RequireExplicitInteract);
                        onTriggerEnter.Invoke(autoExit, new object[] { autoCol });
                        Assert.IsTrue(autoRun.IsCompleted, "Default LevelExitTrigger (RequireExplicitInteract == false) must complete on OnTriggerEnter2D.");
                    }
                    finally
                    {
                        InvokePrivateMethod(autoRun, "OnDisable");
                    }
                }
                finally
                {
                    InvokePrivateMethod(run, "OnDisable");
                }
            }
            finally
            {
                Object.DestroyImmediate(testRoot);
            }
        }

        // ==================== 7. MobFleshSwapLit2D Shader & Warm Amber-Gold Enemy Telegraphs ====================

        [Test]
        public void MobFleshSwapShaderAndEnemyTelegraphs_CompileWithDespillAndVioletRemap_AndAmberGoldGlow()
        {
            Shader shader = Shader.Find(MobFleshSwapShaderName);
            Assert.IsNotNull(shader, $"Shader '{MobFleshSwapShaderName}' could not be resolved.");
            Assert.IsFalse(ShaderUtil.ShaderHasError(shader),
                $"Shader '{MobFleshSwapShaderName}' must compile with 0 errors.");

            Assert.IsTrue(File.Exists(MobFleshSwapShaderPath), $"Missing shader source at '{MobFleshSwapShaderPath}'.");
            string shaderSource = File.ReadAllText(MobFleshSwapShaderPath);
            StringAssert.Contains("ComputeMagentaDespill", shaderSource,
                "MobFleshSwapLit2D.shader must implement magenta BC7 boundary despill.");
            StringAssert.Contains("ComputeShieldVioletWeight", shaderSource,
                "MobFleshSwapLit2D.shader must implement ZombieShield violet remap.");
            StringAssert.Contains("ComputeShieldBrightArmorWeight", shaderSource,
                "MobFleshSwapLit2D.shader must implement ZombieShield bright cyan-armor remap.");
            StringAssert.Contains("ComputeShieldSteelRimWeight", shaderSource,
                "MobFleshSwapLit2D.shader must implement ZombieShield steel-rim remap.");
            StringAssert.Contains("ComputePixelBevelAndEdge", shaderSource,
                "MobFleshSwapLit2D.shader must preserve pixel bevel/edge shading.");
            StringAssert.Contains("isTelegraph", shaderSource,
                "MobFleshSwapLit2D.shader must preserve pixel shading under amber telegraph glow.");

            foreach (string assetPath in new[] { EnemyShieldAssetPath, EnemyArcherAssetPath })
            {
                EnemyData enemy = AssetDatabase.LoadAssetAtPath<EnemyData>(assetPath);
                Assert.IsNotNull(enemy, $"Missing EnemyData asset at '{assetPath}'.");
                Color glow = enemy.GlowColor;
                bool isPureWhite = glow.r > 0.95f && glow.g > 0.95f && glow.b > 0.95f;
                Assert.IsFalse(isPureWhite,
                    $"'{assetPath}' _glowColor must use warm amber-gold instead of pure white.");
                Assert.GreaterOrEqual(glow.r, 0.90f, $"'{assetPath}' _glowColor.r must be warm high-red.");
                Assert.That(glow.g, Is.InRange(0.55f, 0.85f), $"'{assetPath}' _glowColor.g must be warm amber.");
                Assert.LessOrEqual(glow.b, 0.35f, $"'{assetPath}' _glowColor.b must be low-blue amber-gold.");
            }
        }

        // ==================== 8. Stage 2 Ossuary Rebuild & Zero Same-Order Collisions ====================

        [Test]
        public void Stage2MainLevel_OssuaryRebuild_ZeroLegacyGothicProps_NormalMapped1To1_NonPinkMist_AndZeroCollisions()
        {
            _savedScenePath = SceneManager.GetActiveScene().path;
            _openedScene = true;
            EditorSceneManager.OpenScene(Stage2ScenePath, OpenSceneMode.Single);

            Assert.IsNull(GameObject.Find("GothicDungeon_Cathedral_W2"),
                "Legacy GothicDungeon_Cathedral_W2 must not exist in Main_Level.unity.");
            Assert.IsNull(GameObject.Find("GothicDungeon_MoonRays_W2"),
                "Legacy GothicDungeon_MoonRays_W2 must not exist in Main_Level.unity.");

            GameObject ossuaryRoot = GameObject.Find(MainLevelSceneRemediator.OssuaryArchitectureContainerName);
            Assert.IsNotNull(ossuaryRoot, $"Missing '{MainLevelSceneRemediator.OssuaryArchitectureContainerName}' in Main_Level.unity.");

            SpriteRenderer[] props = ossuaryRoot.GetComponentsInChildren<SpriteRenderer>(true);
            Assert.GreaterOrEqual(props.Length, 30,
                $"Ossuary_Architecture_W4 must contain >= 30 normal-mapped 24-PPU props, found {props.Length}.");

            for (int i = 0; i < props.Length; i++)
            {
                SpriteRenderer sr = props[i];
                Assert.IsNotNull(sr.sprite, $"Ossuary prop '{sr.name}' missing Sprite.");
                Assert.IsNotNull(sr.sprite.texture, $"Ossuary prop '{sr.name}' missing Texture.");
                Assert.AreEqual(24f, sr.sprite.pixelsPerUnit, 1e-4f, $"Ossuary prop '{sr.name}' must be 24 PPU.");
                Assert.AreEqual("Sprite-Lit-Default", sr.sharedMaterial?.name,
                    $"Ossuary prop '{sr.name}' must use Sprite-Lit-Default.");
                Assert.AreEqual(Vector3.one, sr.transform.localScale,
                    $"Ossuary prop '{sr.name}' must stay at uniform 1:1 scale.");

                string texPath = AssetDatabase.GetAssetPath(sr.sprite.texture);
                var imp = AssetImporter.GetAtPath(texPath) as TextureImporter;
                Assert.IsNotNull(imp, $"Missing TextureImporter for '{texPath}'.");
                Assert.IsTrue(
                    imp.secondarySpriteTextures != null &&
                    imp.secondarySpriteTextures.Any(s => s.name == OssuaryBiomeImporter.NormalSecondaryTextureName && s.texture != null),
                    $"Ossuary prop texture '{texPath}' must bind '_NormalMap'.");
            }

            // Negative control: ZERO T_GothicDungeon_* sprites anywhere in Main_Level.unity.
            SpriteRenderer[] allRenderers = Object.FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Include);
            var legacyGothicHits = allRenderers
                .Where(sr => sr != null && sr.sprite != null && sr.sprite.texture != null &&
                             sr.sprite.texture.name.StartsWith("T_GothicDungeon_", StringComparison.Ordinal))
                .Select(sr => $"{sr.gameObject.name} ({sr.sprite.texture.name})")
                .ToArray();
            Assert.IsEmpty(legacyGothicHits,
                "Stage 2 Main_Level must contain ZERO T_GothicDungeon_* props: " + string.Join(", ", legacyGothicHits));

            // Non-pink Mat_GroundMist_Gothic check.
            Material mistMat = AssetDatabase.LoadAssetAtPath<Material>(GroundMistGothicMatPath);
            Assert.IsNotNull(mistMat, $"Missing '{GroundMistGothicMatPath}'.");
            Color mistColor = mistMat.GetColor("_MistColor");
            Assert.GreaterOrEqual(mistColor.g, mistColor.r,
                $"Mat_GroundMist_Gothic _MistColor must be non-pink cool ash-slate, got ({mistColor.r:F2},{mistColor.g:F2},{mistColor.b:F2}).");
            Assert.GreaterOrEqual(mistColor.b, mistColor.r,
                $"Mat_GroundMist_Gothic _MistColor must be cool ash-slate (b >= r), got ({mistColor.r:F2},{mistColor.g:F2},{mistColor.b:F2}).");

            // Zero pairwise horizontal+vertical AABB collisions among Ossuary props sharing the same sortingOrder.
            var collisions = new List<string>();
            for (int i = 0; i < props.Length; i++)
            {
                Bounds a = props[i].bounds;
                for (int j = i + 1; j < props.Length; j++)
                {
                    if (props[i].sortingOrder != props[j].sortingOrder)
                        continue;

                    Bounds b = props[j].bounds;
                    float overlapX = Mathf.Min(a.max.x, b.max.x) - Mathf.Max(a.min.x, b.min.x);
                    float overlapY = Mathf.Min(a.max.y, b.max.y) - Mathf.Max(a.min.y, b.min.y);
                    if (overlapX > 0.01f && overlapY > 0.01f)
                    {
                        collisions.Add(
                            $"{props[i].name} vs {props[j].name} (order={props[i].sortingOrder}, ox={overlapX:F2}, oy={overlapY:F2})");
                    }
                }
            }
            Assert.IsEmpty(collisions,
                "Ossuary_Architecture_W4 has same-order prop collisions:\n" + string.Join("\n", collisions));
        }

        // ==================== 9. Pass 2 Closed-Caption Suppression & LP-CODE-REVIEW P1 Locks ====================

        [Test]
        public void AudioCaptionSuppression_BlocksUiClickAndRawKeys_PreservesGameplayCaptions()
        {
            Assert.IsTrue(AudioSettingsService.ShouldSuppressCaption("UiConfirm", "Xác nhận", AudioBus.SfxUi),
                "AudioBus.SfxUi captions must be suppressed.");
            Assert.IsTrue(AudioSettingsService.ShouldSuppressCaption("SFX.UiConfirm", "SFX.UiConfirm", AudioBus.SfxGameplay),
                "Raw SFX.* display strings must be suppressed.");
            Assert.IsTrue(AudioSettingsService.ShouldSuppressCaption("SFX_UiCancel", "SFX_UiCancel", AudioBus.SfxGameplay),
                "Raw SFX_* display strings must be suppressed.");
            Assert.IsTrue(AudioSettingsService.ShouldSuppressCaption("UiHover", "Di chuột", AudioBus.SfxGameplay),
                "UiHover event keys must be suppressed.");
            Assert.IsTrue(AudioSettingsService.ShouldSuppressCaption("EnemyAlert", "   ", AudioBus.SfxGameplay),
                "Whitespace display captions must be suppressed.");
            Assert.IsFalse(AudioSettingsService.ShouldSuppressCaption("EnemyCharge", "[Địch chuẩn bị tấn công]", AudioBus.SfxGameplay),
                "Localized gameplay telegraph captions must remain allowed.");

            int received = 0;
            string lastText = null;
            Action<AudioCaptionEvent> handler = evt =>
            {
                received++;
                lastText = evt.DisplayText;
            };

            try
            {
                AudioSettingsService.OnAudioCaptionEvent += handler;

                AudioSettingsService.EmitCaption("UiConfirm", "SFX.UiConfirm", AudioBus.SfxUi, AudioPriority.Low, 0f);
                AudioSettingsService.EmitCaption("UiCancel", "SFX.UiCancel", AudioBus.SfxGameplay, AudioPriority.Normal, 0f);
                Assert.AreEqual(0, received, "Suppressed UI/raw-key captions must not fire OnAudioCaptionEvent.");

                AudioSettingsService.EmitCaption("EnemyCharge", "[Địch chuẩn bị tấn công]", AudioBus.SfxGameplay, AudioPriority.High, 0.5f);
                Assert.AreEqual(1, received, "Gameplay telegraph caption must still fire OnAudioCaptionEvent.");
                Assert.AreEqual("[Địch chuẩn bị tấn công]", lastText);
            }
            finally
            {
                AudioSettingsService.OnAudioCaptionEvent -= handler;
            }
        }

        [Test]
        public void TacticsTempo_PowerScrollUnpauseRestore_AndDaExitNoPromptLeak_WorkEndToEnd()
        {
            // 1. LP-CODE-REVIEW P1-1: PlayerBow exposes live Tactics tempo scaling (1.0 at L1 -> 0.84 at L3) and applies it in TryFire/PlayerBowAttackState.
            var bowRoot = new GameObject("Wave4Test_TacticsBowRoot");
            try
            {
                var health = bowRoot.AddComponent<Health>();
                health.Initialize(100, 0f);
                var bow = bowRoot.AddComponent<PlayerBow>();
                var stats = new PlayerRunStats(health);
                SetPrivateField(bow, "_stats", stats);
                Assert.AreEqual(1.0f, bow.TempoMultiplier, 1e-4f, "Tactics L1 TempoMultiplier must equal 1.0.");

                stats.RestoreProgress(new PlayerRunStats.Progress(brutality: 0, tactics: 1, survival: 0, currentHealth: 100));
                Assert.AreEqual(0.92f, bow.TempoMultiplier, 1e-4f, "Tactics L2 TempoMultiplier must drop to 0.92.");
                stats.RestoreProgress(new PlayerRunStats.Progress(brutality: 0, tactics: 2, survival: 0, currentHealth: 100));
                Assert.AreEqual(0.84f, bow.TempoMultiplier, 1e-4f, "Tactics L3 TempoMultiplier must drop to 0.84.");

                string bowSource = File.ReadAllText("Assets/_Project/Features/Player/Scripts/PlayerBow.cs");
                StringAssert.Contains("shot.Cooldown * TempoMultiplier", bowSource,
                    "PlayerBow.TryFire must scale cooldown by TempoMultiplier.");
                string bowStateSource = File.ReadAllText("Assets/_Project/Features/Player/Scripts/StateMachine/States/PlayerBowAttackState.cs");
                StringAssert.Contains("_shot.ChargeTime * tempo", bowStateSource,
                    "PlayerBowAttackState must scale ChargeTime by Tactics tempo.");
            }
            finally
            {
                Object.DestroyImmediate(bowRoot);
            }

            // 2. LP-CODE-REVIEW P1-2: PowerScrollPickup restores _prompt visibility cleanly after Pause -> Resume.
            var scrollGo = new GameObject("Wave4Test_ScrollPause");
            var promptGo = new GameObject("Prompt", typeof(TextMesh));
            promptGo.transform.SetParent(scrollGo.transform, false);
            promptGo.GetComponent<TextMesh>().text = "Nâng cấp";
            try
            {
                var scroll = scrollGo.AddComponent<PowerScrollPickup>();
                SetPrivateField(scroll, "_prompt", promptGo);
                scroll.SetFocused(true);
                Assert.IsTrue(promptGo.activeSelf, "Focused scroll prompt must start visible when unpaused.");

                MenuPauseState.Acquire();
                InvokePrivateMethod(scroll, "Update");
                Assert.IsFalse(promptGo.activeSelf, "Focused scroll prompt must hide while paused.");

                MenuPauseState.Release();
                InvokePrivateMethod(scroll, "Update");
                Assert.IsTrue(promptGo.activeSelf, "Focused scroll prompt must automatically restore after unpausing.");
            }
            finally
            {
                while (MenuPauseState.IsPaused)
                    MenuPauseState.Release();
                Object.DestroyImmediate(scrollGo);
            }

            // 3. LP-CODE-REVIEW P1-3: Default synthetic LevelExitTrigger (BossDeath DAExit, RequireExplicitInteract == false) NEVER displays Stage 2 prompt.
            var daRoot = new GameObject("Wave4Test_DaExitRoot");
            try
            {
                var session = daRoot.AddComponent<RunSession>();
                var exitGo = new GameObject("DAExit", typeof(BoxCollider2D), typeof(LevelExitTrigger));
                exitGo.transform.SetParent(daRoot.transform, false);
                var trigger = exitGo.GetComponent<LevelExitTrigger>();
                trigger.Configure(session);
                Assert.IsFalse(trigger.RequireExplicitInteract);

                var playerGo = new GameObject("Player", typeof(BoxCollider2D), typeof(Health));
                playerGo.layer = 7;
                playerGo.transform.SetParent(daRoot.transform, false);
                var health = playerGo.GetComponent<Health>();
                health.Initialize(100, 0f);
                var playerCol = playerGo.GetComponent<BoxCollider2D>();

                trigger.SetCustomTransitionHandler(_ => true);
                InvokePrivateMethod(trigger, "OnTriggerEnter2D", playerCol);
                trigger.RefreshVisualState();
                Assert.IsFalse(trigger.PromptVisible,
                    "BossDeath DAExit (RequireExplicitInteract == false) must NEVER show Stage 2 prompt.");
            }
            finally
            {
                Object.DestroyImmediate(daRoot);
            }
        }

        // ==================== Helpers ====================

        private static StatUpgradeOption CreateScrollOptionCard(
            Transform parent,
            string name,
            CombatStat stat,
            ScrollUpgradeMenu ownerMenu)
        {
            var cardGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            cardGo.transform.SetParent(parent, false);
            var previewGo = new GameObject("Preview", typeof(RectTransform), typeof(Text));
            previewGo.transform.SetParent(cardGo.transform, false);
            var levelGo = new GameObject("HudLevel", typeof(RectTransform), typeof(Text));
            levelGo.transform.SetParent(cardGo.transform, false);

            var option = cardGo.AddComponent<StatUpgradeOption>();
            SetPrivateField(option, "_stat", stat);
            SetPrivateField(option, "_button", cardGo.GetComponent<Button>());
            SetPrivateField(option, "_preview", previewGo.GetComponent<Text>());
            SetPrivateField(option, "_hudLevel", levelGo.GetComponent<Text>());
            if (ownerMenu != null)
                option.BindMenu(ownerMenu);
            return option;
        }

        private static void AssertZeroLegacyTriplePromptBadges(string sceneLabel)
        {
            var violations = new List<string>();
            foreach (Text t in Object.FindObjectsByType<Text>(FindObjectsInactive.Include))
            {
                if (t == null || string.IsNullOrEmpty(t.text))
                    continue;
                if (t.text.IndexOf("[E/△/Y]", StringComparison.Ordinal) >= 0 ||
                    t.text.IndexOf("[E / △ / Y]", StringComparison.Ordinal) >= 0)
                {
                    violations.Add($"Text '{t.gameObject.name}': '{t.text}'");
                }
            }

            foreach (TextMesh tm in Object.FindObjectsByType<TextMesh>(FindObjectsInactive.Include))
            {
                if (tm == null || string.IsNullOrEmpty(tm.text))
                    continue;
                if (tm.text.IndexOf("[E/△/Y]", StringComparison.Ordinal) >= 0 ||
                    tm.text.IndexOf("[E / △ / Y]", StringComparison.Ordinal) >= 0)
                {
                    violations.Add($"TextMesh '{tm.gameObject.name}': '{tm.text}'");
                }
            }

            Assert.IsEmpty(violations,
                $"[{sceneLabel}] Legacy hardcoded [E/△/Y] prompts found:\n" + string.Join("\n", violations));
        }

        private static void AssertNotBannedFont(Font font, string context)
        {
            Assert.IsNotNull(font, $"{context} resolved a null Font.");
            string name = font.name ?? string.Empty;
            Assert.IsFalse(
                name.IndexOf("LegacyRuntime", StringComparison.OrdinalIgnoreCase) >= 0 ||
                string.Equals(name, "Arial", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "Segoe UI", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "Liberation Sans", StringComparison.OrdinalIgnoreCase),
                $"{context} resolved banned default font '{name}'.");
        }

        private static T GetPrivateField<T>(object target, string fieldName)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Missing private field '{fieldName}' on {target.GetType().Name}.");
            return (T)field.GetValue(target);
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Missing private field '{fieldName}' on {target.GetType().Name}.");
            field.SetValue(target, value);
        }

        private static void InvokePrivateMethod(object target, string methodName, params object[] args)
        {
            Type[] argTypes = args == null || args.Length == 0
                ? Type.EmptyTypes
                : args.Select(a => a.GetType()).ToArray();
            MethodInfo method = target.GetType().GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.NonPublic,
                binder: null,
                types: argTypes,
                modifiers: null);
            Assert.IsNotNull(method, $"Missing private method '{methodName}' on {target.GetType().Name}.");
            method.Invoke(target, args);
        }
    }
}
