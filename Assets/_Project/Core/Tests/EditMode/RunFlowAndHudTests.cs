using System;
using System.Reflection;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.Enemies;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.RunFlow;
using DeadCells.VFX;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DeadCells.Core.Tests
{
    public sealed class RunFlowAndHudTests
    {
        private GameObject _root;
        private float _savedTimeScale;

        [SetUp]
        public void SetUp()
        {
            _savedTimeScale = Time.timeScale;
            _root = new GameObject("__RunFlowHudTestRoot");
        }

        [TearDown]
        public void TearDown()
        {
            RunSession.ClearContinuation();
            Time.timeScale = _savedTimeScale;
            if (_root != null)
                Object.DestroyImmediate(_root);
        }

        [Test]
        public void Continuation_IsConsumedOnce_AndWrongSceneClearsIt()
        {
            var snapshot = new PlayerController.RunProgress(
                new PlayerRunStats.Progress(2, 3, 4, 51),
                new PlayerWeaponLoadout.Progress(true, false, PlayerWeaponSlot.Sword));
            var take = typeof(RunSession).GetMethod("TakeContinuation", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(take);
            Assert.IsFalse(RunSession.TryStageContinuation(RunSession.SecondStagePath, snapshot));
            Assert.IsTrue(RunSession.TryStageContinuation(RunSession.FirstStagePath, snapshot));
            Assert.IsFalse(RunSession.TryStageContinuation(RunSession.FirstStagePath, snapshot));

            Assert.IsNull(take.Invoke(null, new object[] { RunSession.FirstStagePath }));
            Assert.IsNull(take.Invoke(null, new object[] { RunSession.SecondStagePath }));

            Assert.IsTrue(RunSession.TryStageContinuation(RunSession.FirstStagePath, snapshot));
            var progress = (PlayerController.RunProgress)take.Invoke(null, new object[] { RunSession.SecondStagePath });
            Assert.AreEqual(51, progress.Stats.CurrentHealth);
            Assert.AreEqual(PlayerWeaponSlot.Sword, progress.Weapons.Equipped);
            Assert.IsNull(take.Invoke(null, new object[] { RunSession.SecondStagePath }));

            Assert.IsTrue(RunSession.TryStageContinuation(RunSession.FirstStagePath, snapshot));
            RunSession.ClearContinuation();
            Assert.IsNull(take.Invoke(null, new object[] { RunSession.SecondStagePath }));
        }

        [Test]
        public void RestorePlayerProgress_UpdatesStatsAndEquipmentWithoutCombatOrPickupEvents()
        {
            var health = _root.AddComponent<Health>();
            health.Initialize(100, 0f);
            var stats = new PlayerRunStats(health);
            var weapons = new PlayerWeaponLoadout(false);
            int damageEvents = 0;
            int acquireEvents = 0;
            int statChanges = 0;
            int equipmentChanges = 0;
            health.Damaged += _ => damageEvents++;
            health.Died += _ => damageEvents++;
            stats.Changed += () => statChanges++;
            weapons.Acquired += _ => acquireEvents++;
            weapons.Changed += _ => equipmentChanges++;

            stats.RestoreProgress(new PlayerRunStats.Progress(2, 1, 3, 58));
            weapons.RestoreProgress(new PlayerWeaponLoadout.Progress(false, true, PlayerWeaponSlot.Bow));

            Assert.AreEqual(58, health.Current);
            Assert.Greater(health.Max, 100);
            Assert.AreEqual(3, stats.Level(CombatStat.Brutality));
            Assert.AreEqual(2, stats.Level(CombatStat.Tactics));
            Assert.AreEqual(4, stats.Level(CombatStat.Survival));
            Assert.IsTrue(weapons.Owns(PlayerWeaponSlot.Bow));
            Assert.IsFalse(weapons.Owns(PlayerWeaponSlot.Sword));
            Assert.AreEqual(PlayerWeaponSlot.Bow, weapons.Equipped);
            Assert.AreEqual(0, damageEvents);
            Assert.AreEqual(0, acquireEvents);
            Assert.AreEqual(1, statChanges);
            Assert.AreEqual(1, equipmentChanges);
        }

        [Test]
        public void DefeatScreen_WhenTimeScaleIsZero_RevealsPanelAfterUnscaledDelay()
        {
            var healthGo = new GameObject("PlayerHealth");
            healthGo.transform.SetParent(_root.transform);
            var health = healthGo.AddComponent<Health>();
            health.RestoreFull(); // Awake() does not run in EditMode; initialize Current = Max (100)

            var runGo = new GameObject("RunSession");
            runGo.transform.SetParent(_root.transform);
            var run = runGo.AddComponent<RunSession>();
            SetPrivateField(run, "_playerHealth", health);
            InvokePrivateMethod(run, "OnEnable");

            var panel = new GameObject("DefeatPanel");
            panel.transform.SetParent(_root.transform);
            panel.SetActive(false);

            var retryGo = new GameObject("RetryButton");
            retryGo.transform.SetParent(panel.transform);
            var retryButton = retryGo.AddComponent<Button>();

            var defeatGo = new GameObject("DefeatScreen");
            defeatGo.transform.SetParent(_root.transform);
            var defeatScreen = defeatGo.AddComponent<DefeatScreen>();
            SetPrivateField(defeatScreen, "_run", run);
            SetPrivateField(defeatScreen, "_panel", panel);
            SetPrivateField(defeatScreen, "_retry", retryButton);
            SetPrivateField(defeatScreen, "_revealDelay", 0.4f);
            InvokePrivateMethod(defeatScreen, "OnEnable");

            // Simulate fatal hit occurring while HitStop holds Time.timeScale == 0f
            Time.timeScale = 0f;
            health.TakeDamage(new DamageInfo(999, 1, 0f, 0f, false, _root));
            Assert.IsTrue(run.IsDefeated, "Fatal damage must mark RunSession as defeated.");
            Assert.IsFalse(panel.activeSelf, "Panel must wait for reveal delay before becoming active.");

            defeatScreen.TickUnscaled(0.25f);
            Assert.IsFalse(panel.activeSelf, "Panel must still be hidden at 0.25s < 0.40s unscaled delay.");

            defeatScreen.TickUnscaled(0.20f);
            Assert.IsTrue(panel.activeSelf, "Panel must reveal once unscaled elapsed time reaches 0.40s even when Time.timeScale == 0.");

            InvokePrivateMethod(defeatScreen, "OnDisable");
            InvokePrivateMethod(run, "OnDisable");
        }

        [Test]
        public void RunSession_CompleteRun_LocksOutcomeAndPreventsSubsequentDefeat()
        {
            var health = _root.AddComponent<Health>();
            health.RestoreFull(); // Awake() does not run in EditMode; initialize Current = Max (100)

            var runGo = new GameObject("RunSession");
            runGo.transform.SetParent(_root.transform);
            var run = runGo.AddComponent<RunSession>();
            SetPrivateField(run, "_playerHealth", health);
            InvokePrivateMethod(run, "OnEnable");

            int completedCount = 0;
            int defeatedCount = 0;
            run.Completed += () => completedCount++;
            run.Defeated += () => defeatedCount++;

            Assert.IsTrue(run.CompleteRun(), "First CompleteRun() on live session must succeed.");
            Assert.IsTrue(run.IsCompleted);
            Assert.IsFalse(run.IsDefeated);
            Assert.AreEqual(1, completedCount);

            // Duplicate CompleteRun or late damage after victory must be ignored
            Assert.IsFalse(run.CompleteRun(), "Second CompleteRun() must return false.");
            health.TakeDamage(new DamageInfo(999, 1, 0f, 0f, false, _root));
            Assert.IsFalse(run.IsDefeated, "Player dying after CompleteRun() must not flip session to Defeated.");
            Assert.AreEqual(0, defeatedCount);
            Assert.AreEqual(1, completedCount);

            InvokePrivateMethod(run, "OnDisable");
        }

        [Test]
        public void HealthBarView_WhenDamaged_SnapsPrimaryFillAndTrailsSecondaryFillSmoothly()
        {
            var fillGo = new GameObject("Fill", typeof(RectTransform));
            fillGo.transform.SetParent(_root.transform);
            var fillRect = fillGo.GetComponent<RectTransform>();
            fillRect.anchorMax = Vector2.one;

            var trailGo = new GameObject("TrailFill", typeof(RectTransform));
            trailGo.transform.SetParent(_root.transform);
            var trailRect = trailGo.GetComponent<RectTransform>();
            trailRect.anchorMax = Vector2.one;

            var textGo = new GameObject("ValueText", typeof(RectTransform));
            textGo.transform.SetParent(_root.transform);
            var valueText = textGo.AddComponent<Text>();

            var view = _root.AddComponent<HealthBarView>();
            SetPrivateField(view, "_fill", fillRect);
            SetPrivateField(view, "_trailFill", trailRect);
            SetPrivateField(view, "_value", valueText);
            SetPrivateField(view, "_trailHoldDuration", 0.15f);
            SetPrivateField(view, "_trailShrinkSpeed", 2.0f);

            view.Render(100, 100);
            Assert.AreEqual(1.0f, fillRect.anchorMax.x, 0.001f);
            Assert.AreEqual(1.0f, trailRect.anchorMax.x, 0.001f);

            // Take damage from 100 -> 40
            view.Render(40, 100);
            Assert.AreEqual(0.40f, fillRect.anchorMax.x, 0.001f, "Primary fill must snap immediately to 0.40.");
            Assert.AreEqual(1.00f, trailRect.anchorMax.x, 0.001f, "Damage trail fill must hold at 1.00 initially.");
            Assert.AreEqual("40 / 100", valueText.text);

            // During hold window (0.10s < 0.15s), trail remains at 1.00
            view.TickTrail(0.10f);
            Assert.AreEqual(1.00f, trailRect.anchorMax.x, 0.001f);

            // Past hold window (+0.10s => 0.05s of shrink at 2.0/s => 1.00 - 0.10 = 0.90)
            view.TickTrail(0.10f);
            Assert.AreEqual(0.90f, trailRect.anchorMax.x, 0.001f);

            // Healing from 40 -> 80 while trail is at 0.90 snaps primary to 0.80; healing above trail snaps both
            view.Render(95, 100);
            Assert.AreEqual(0.95f, fillRect.anchorMax.x, 0.001f);
            Assert.AreEqual(0.95f, trailRect.anchorMax.x, 0.001f, "Healing above current trail must pull trail up to match current fill.");
        }

        [Test]
        public void DefeatScreen_WhenRunCompleted_RevealsVictoryPanelAndBlocksSubsequentPlayerDamage()
        {
            var healthGo = new GameObject("PlayerHealth");
            healthGo.transform.SetParent(_root.transform);
            var health = healthGo.AddComponent<Health>();
            health.RestoreFull();

            var runGo = new GameObject("RunSession");
            runGo.transform.SetParent(_root.transform);
            var run = runGo.AddComponent<RunSession>();
            SetPrivateField(run, "_playerHealth", health);
            InvokePrivateMethod(run, "OnEnable");

            var panel = new GameObject("EndPanel");
            panel.transform.SetParent(_root.transform);
            panel.SetActive(false);

            var heading = new GameObject("Heading", typeof(RectTransform)).AddComponent<Text>();
            heading.transform.SetParent(panel.transform);
            var description = new GameObject("Description", typeof(RectTransform)).AddComponent<Text>();
            description.transform.SetParent(panel.transform);
            var retryButton = new GameObject("Retry", typeof(RectTransform)).AddComponent<Button>();
            retryButton.transform.SetParent(panel.transform);

            var screen = new GameObject("DefeatScreen").AddComponent<DefeatScreen>();
            screen.transform.SetParent(_root.transform);
            SetPrivateField(screen, "_run", run);
            SetPrivateField(screen, "_panel", panel);
            SetPrivateField(screen, "_retry", retryButton);
            TrySetPrivateField(screen, "_heading", heading);
            TrySetPrivateField(screen, "_description", description);
            SetPrivateField(screen, "_revealDelay", 0.4f);
            InvokePrivateMethod(screen, "OnEnable");

            Assert.IsTrue(run.CompleteRun());
            Assert.IsTrue(panel.activeSelf, "Victory must immediately reveal the end-of-run panel with Retry available.");
            Assert.AreEqual("Hoàn thành màn!", heading.text);
            Assert.AreEqual("Bạn đã vượt qua khu giam giữ. Chọn Chơi lại để bắt đầu lượt mới.", description.text);

            // Late damage after Victory must be blocked by RunSession's DamageFilter
            Assert.IsFalse(health.TakeDamage(new DamageInfo(999, 1, 0f, 0f, false, _root)),
                "Player must be damage-immune once RunSession completes.");
            Assert.IsTrue(health.IsAlive);

            InvokePrivateMethod(screen, "OnDisable");
            InvokePrivateMethod(run, "OnDisable");
        }

        [Test]
        public void RunSession_CompleteRun_BlocksDamageAndLocksPlayerControlAndBodyPhysics()
        {
            var playerGo = new GameObject("Player");
            playerGo.transform.SetParent(_root.transform);
            var rb = playerGo.AddComponent<Rigidbody2D>();
            rb.simulated = true;
            rb.linearVelocity = new Vector2(6f, -3f);
            rb.angularVelocity = 12f;

            var health = playerGo.AddComponent<Health>();
            health.RestoreFull(); // Awake() does not run in EditMode; initialize Current = Max (100)

            var inputReader = playerGo.AddComponent<PlayerInputReader>();
            var controller = playerGo.AddComponent<PlayerController>();
            Assert.IsTrue(inputReader.enabled);
            Assert.IsTrue(controller.enabled);

            var runGo = new GameObject("RunSession");
            runGo.transform.SetParent(_root.transform);
            var run = runGo.AddComponent<RunSession>();
            SetPrivateField(run, "_playerHealth", health);
            InvokePrivateMethod(run, "OnEnable");

            Assert.IsTrue(run.CompleteRun(), "CompleteRun() must succeed on a live session.");
            Assert.IsTrue(run.IsCompleted);
            Assert.IsFalse(health.TakeDamage(new DamageInfo(999, 1, 0f, 0f, false, _root)),
                "Player must be damage-immune once RunSession completes.");
            Assert.IsTrue(health.IsAlive);
            Assert.IsFalse(inputReader.enabled, "PlayerInputReader must be disabled once RunSession completes.");
            Assert.IsFalse(controller.enabled, "PlayerController must be disabled once RunSession completes.");
            Assert.IsFalse(rb.simulated, "Player Rigidbody2D simulation must be disabled once RunSession completes.");
            Assert.AreEqual(Vector2.zero, rb.linearVelocity, "Player linearVelocity must be zeroed once RunSession completes.");
            Assert.AreEqual(0f, rb.angularVelocity, 0.0001f, "Player angularVelocity must be zeroed once RunSession completes.");

            InvokePrivateMethod(run, "OnDisable");
        }

        [Test]
        public void PlayerHudPrefab_WiresHealthBarTrailFillImageBehindPrimaryFill()
        {
            var hudPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Project/Features/HUD/Prefabs/PlayerHUD.prefab");
            Assert.IsNotNull(hudPrefab, "PlayerHUD.prefab must exist.");

            var view = hudPrefab.GetComponentInChildren<HealthBarView>(true);
            Assert.IsNotNull(view, "PlayerHUD.prefab must contain HealthBarView.");

            var fillField = typeof(HealthBarView).GetField("_fill", BindingFlags.Instance | BindingFlags.NonPublic);
            var trailField = typeof(HealthBarView).GetField("_trailFill", BindingFlags.Instance | BindingFlags.NonPublic);
            var fillRect = fillField.GetValue(view) as RectTransform;
            var trailRect = trailField.GetValue(view) as RectTransform;

            Assert.IsNotNull(fillRect, "HealthBarView._fill must be assigned.");
            Assert.IsNotNull(trailRect, "PlayerHUD.prefab must wire HealthBarView._trailFill to a live TrailFill RectTransform.");
            Assert.AreNotEqual(fillRect, trailRect, "_trailFill must be a distinct RectTransform from _fill.");
            Assert.AreEqual(fillRect.parent, trailRect.parent, "TrailFill must be a sibling of Fill under Track.");
            Assert.Less(trailRect.GetSiblingIndex(), fillRect.GetSiblingIndex(),
                "TrailFill must render BEHIND Fill (lower sibling index).");
            Assert.IsNotNull(trailRect.GetComponent<Image>(), "TrailFill must have a UI Image component.");
        }

        [Test]
        public void EnemyImpactFeedback_DoesNotDuplicateHealthBarOrDamageNumber_WhileKeepingAudioAndVfx()
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.SetPixels(new[] { Color.red, Color.red, Color.red, Color.red });
            tex.Apply();
            var sprite = Sprite.Create(tex, new Rect(0f, 0f, 2f, 2f), new Vector2(0.5f, 0.5f), 32f);
            var bloodDef = VfxDefinition.Create("TestBlood", new[] { sprite }, 30f, 1f, 1, 1);
            var flashDef = VfxDefinition.Create("TestFlash", new[] { sprite }, 30f, 1f, 1, 1);
            var hitClip = AudioClip.Create("TestHit", 441, 1, 44100, false);

            try
            {
                var enemyGo = new GameObject("Enemy");
                enemyGo.transform.SetParent(_root.transform);
                var body = enemyGo.AddComponent<BoxCollider2D>();
                body.offset = new Vector2(0f, 0.75f);
                body.size = new Vector2(1f, 1.5f);
                var health = enemyGo.AddComponent<Health>();
                health.Initialize(100, 0f);

                var enemyBar = enemyGo.AddComponent<EnemyHealthBar>();
                enemyBar.Setup(health, body);

                var barRenderers = enemyGo.GetComponentsInChildren<SpriteRenderer>(true);
                Assert.IsNotEmpty(barRenderers, "EnemyHealthBar.Setup must create bar SpriteRenderers.");
                foreach (var sr in barRenderers)
                {
                    Assert.AreEqual("VFX", sr.sortingLayerName,
                        $"EnemyHealthBar '{sr.name}' must render on VFX sorting layer.");
                }

                DamagePopup.Prewarm();
                DamagePopup.Spawn(Vector3.zero, 15, 1, false);
                var popups = Object.FindObjectsByType<DamagePopup>(FindObjectsInactive.Include);
                Assert.IsNotEmpty(popups, "DamagePopup must exist after Prewarm/Spawn.");
                foreach (var popup in popups)
                {
                    Assert.AreEqual("VFX", popup.GetComponent<MeshRenderer>().sortingLayerName,
                        "DamagePopup MeshRenderer must render on VFX sorting layer.");
                }

                var vfxGo = new GameObject("VfxSpawner");
                vfxGo.transform.SetParent(_root.transform);
                var vfx = vfxGo.AddComponent<VfxSpawner>();
                SetPrivateField(vfx, "_prewarm", Array.Empty<VfxDefinition>());
                InvokePrivateMethod(vfx, "Awake");

                var numberPrefabGo = new GameObject("NumberTemplate");
                numberPrefabGo.transform.SetParent(_root.transform);
                numberPrefabGo.SetActive(false);
                var labelText = new GameObject("Label").AddComponent<TextMesh>();
                labelText.transform.SetParent(numberPrefabGo.transform);
                var shadowText = new GameObject("Shadow").AddComponent<TextMesh>();
                shadowText.transform.SetParent(numberPrefabGo.transform);
                var numberPrefab = numberPrefabGo.AddComponent<FloatingDamageNumber>();
                SetPrivateField(numberPrefab, "_label", labelText);
                SetPrivateField(numberPrefab, "_shadow", shadowText);

                var barGo = new GameObject("LegacyBar");
                barGo.transform.SetParent(_root.transform);
                barGo.SetActive(true);
                var fillGo = new GameObject("Fill");
                fillGo.transform.SetParent(barGo.transform);

                var fbGo = new GameObject("EnemyImpactFeedback");
                fbGo.transform.SetParent(_root.transform);
                var audio = fbGo.AddComponent<AudioSource>();
                var feedback = fbGo.AddComponent<EnemyImpactFeedback>();
                SetPrivateField(feedback, "_target", health);
                SetPrivateField(feedback, "_body", body);
                SetPrivateField(feedback, "_vfx", vfx);
                SetPrivateField(feedback, "_impactBlood", bloodDef);
                SetPrivateField(feedback, "_defeatBlood", bloodDef);
                SetPrivateField(feedback, "_impactFlash", flashDef);
                SetPrivateField(feedback, "_audio", audio);
                SetPrivateField(feedback, "_hitSound", hitClip);
                SetPrivateField(feedback, "_fatalSound", hitClip);
                SetPrivateField(feedback, "_numberPrefab", numberPrefab);
                SetPrivateField(feedback, "_bar", barGo);
                SetPrivateField(feedback, "_fill", fillGo.transform);

                InvokePrivateMethod(feedback, "Awake");
                Assert.IsFalse(barGo.activeSelf, "EnemyImpactFeedback.Awake must hide legacy _bar.");
                InvokePrivateMethod(feedback, "OnEnable");

                Assert.IsTrue(health.TakeDamage(new DamageInfo(25, 1, 0f, 0f, false, _root)));
                Assert.IsFalse(barGo.activeSelf, "Legacy _bar must stay inactive on hit (EnemyHealthBar owns enemy bar).");
                Assert.AreEqual(0, fbGo.GetComponentsInChildren<FloatingDamageNumber>(true).Length,
                    "EnemyImpactFeedback must not instantiate FloatingDamageNumber children (DamagePopup owns numbers).");
                Assert.GreaterOrEqual(vfxGo.transform.childCount, 2,
                    "EnemyImpactFeedback must still play blood and impact flash VFX.");

                Assert.IsTrue(health.TakeDamage(new DamageInfo(200, 1, 0f, 0f, true, _root)));
                Assert.IsFalse(barGo.activeSelf, "Legacy _bar must stay inactive on defeat.");
                Assert.AreEqual(0, fbGo.GetComponentsInChildren<FloatingDamageNumber>(true).Length);

                InvokePrivateMethod(feedback, "OnDisable");
            }
            finally
            {
                DamagePopup.ClearPoolForTests();
                foreach (var popup in Object.FindObjectsByType<DamagePopup>(FindObjectsInactive.Include))
                {
                    if (popup != null)
                        Object.DestroyImmediate(popup.gameObject);
                }
                VfxRecolor.ClearCacheAndDestroy();
                Object.DestroyImmediate(hitClip);
                Object.DestroyImmediate(flashDef);
                Object.DestroyImmediate(bloodDef);
                Object.DestroyImmediate(sprite);
                Object.DestroyImmediate(tex);
            }
        }

        [Test]
        public void VfxRecolor_ClearCacheAndDestroy_DestroysProceduralTexturesSpritesAndDefinitions()
        {
            VfxRecolor.ClearCacheAndDestroy();

            var sourceTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            sourceTex.SetPixels(new[] { Color.red, Color.red, Color.red, Color.red });
            sourceTex.Apply();
            var sourceSprite = Sprite.Create(sourceTex, new Rect(0f, 0f, 2f, 2f), new Vector2(0.5f, 0.5f), 32f);
            var sourceDef = VfxDefinition.Create("SourceRedVfx", new[] { sourceSprite }, 24f, 1f, 2, 1);

            try
            {
                VfxDefinition blueDef = VfxRecolor.Blue(sourceDef);
                Assert.IsNotNull(blueDef);
                Assert.AreNotSame(sourceDef, blueDef);
                Assert.AreEqual(1, blueDef.Frames.Length);

                Sprite blueSprite = blueDef.Frames[0];
                Texture2D blueTex = blueSprite != null ? blueSprite.texture : null;
                Assert.IsNotNull(blueSprite);
                Assert.IsNotNull(blueTex);
                Assert.AreEqual(HideFlags.HideAndDontSave, blueSprite.hideFlags);
                Assert.AreEqual(HideFlags.HideAndDontSave, blueTex.hideFlags);
                Assert.IsFalse(blueTex.isReadable, "Recolored texture must release CPU memory via makeNoLongerReadable.");

                VfxRecolor.ClearCacheAndDestroy();
                Assert.IsTrue(blueDef == null, "ClearCacheAndDestroy must destroy cached VfxDefinition.");
                Assert.IsTrue(blueSprite == null, "ClearCacheAndDestroy must destroy cached recolored Sprite.");
                Assert.IsTrue(blueTex == null, "ClearCacheAndDestroy must destroy cached recolored Texture2D.");
            }
            finally
            {
                VfxRecolor.ClearCacheAndDestroy();
                Object.DestroyImmediate(sourceDef);
                Object.DestroyImmediate(sourceSprite);
                Object.DestroyImmediate(sourceTex);
            }
        }

        [Test]
        public void DarkFantasyHud_ReusesHealthBarTrailFill_AndProvidesFallbackFont()
        {
            var rootRect = new GameObject("HealthBarRoot", typeof(RectTransform)).GetComponent<RectTransform>();
            rootRect.SetParent(_root.transform, false);

            var frameGo = new GameObject("Frame", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(rootRect, false);

            var trackGo = new GameObject("Track", typeof(RectTransform), typeof(Image));
            trackGo.transform.SetParent(rootRect, false);

            var trailGo = new GameObject("TrailFill", typeof(RectTransform), typeof(Image));
            trailGo.transform.SetParent(trackGo.transform, false);
            var trailRect = trailGo.GetComponent<RectTransform>();
            var trailImage = trailGo.GetComponent<Image>();
            trailImage.color = Color.white;

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(trackGo.transform, false);
            var fillRect = fillGo.GetComponent<RectTransform>();
            var fillImage = fillGo.GetComponent<Image>();
            fillImage.color = Color.white;

            var highlightGo = new GameObject("Highlight", typeof(RectTransform), typeof(Image));
            highlightGo.transform.SetParent(trackGo.transform, false);

            var valueGo = new GameObject("Value", typeof(RectTransform));
            valueGo.transform.SetParent(rootRect, false);
            var valueText = valueGo.AddComponent<Text>();

            var view = rootRect.gameObject.AddComponent<HealthBarView>();
            SetPrivateField(view, "_fill", fillRect);
            SetPrivateField(view, "_trailFill", trailRect);
            SetPrivateField(view, "_value", valueText);
            Assert.AreSame(trailRect, view.TrailFill, "HealthBarView.TrailFill must expose _trailFill.");

            var hudGo = new GameObject("DarkFantasyHud");
            hudGo.transform.SetParent(_root.transform, false);
            var hud = hudGo.AddComponent<DarkFantasyHud>();

            try
            {
                InvokePrivateMethod(hud, "Start");

                Assert.IsNull(trackGo.transform.Find("DamageTrail"),
                    "DarkFantasyHud must not create a duplicate DamageTrail child.");
                Assert.AreEqual((Color)new Color32(196, 88, 30, 255), trailImage.color,
                    "DarkFantasyHud must tint HealthBarView.TrailFill to Ember.");
                Assert.IsNotNull(valueText.font, "DarkFantasyHud must resolve a non-null fallback or OS font.");
            }
            finally
            {
                typeof(DarkFantasyHud)
                    .GetMethod("ResetStatics", BindingFlags.Static | BindingFlags.NonPublic)
                    ?.Invoke(null, null);
            }
        }

        [Test]
        public void ScriptableObjectDataAssets_DeserializeAllEncapsulatedFieldsCleanly()
        {
            var enemyExpectations = new (string Path, string DcId, int SkillCount, EnemyAttackKind PrimaryKind, int PrimaryDamage)[]
            {
                ("Assets/_Project/Features/Enemies/Data/Enemy_Zombie.asset", "Zombie", 2, EnemyAttackKind.Melee, 10),
                ("Assets/_Project/Features/Enemies/Data/Enemy_Shield.asset", "Shield", 1, EnemyAttackKind.Dash, 10),
                ("Assets/_Project/Features/Enemies/Data/Enemy_Archer.asset", "Archer", 1, EnemyAttackKind.Shoot, 12),
                ("Assets/_Project/Features/Enemies/Data/Enemy_Grenadier.asset", "Grenader", 1, EnemyAttackKind.Grenade, 15),
                ("Assets/_Project/Features/Enemies/Data/Enemy_Rat.asset", "Rat", 1, EnemyAttackKind.Lunge, 5),
            };

            foreach (var expected in enemyExpectations)
            {
                var enemy = UnityEditor.AssetDatabase.LoadAssetAtPath<EnemyData>(expected.Path);
                Assert.IsNotNull(enemy, $"Failed to load {expected.Path}");
                Assert.AreEqual(expected.DcId, enemy.DcId, $"Unexpected DcId on {expected.Path}");
                Assert.IsNotNull(enemy.Skills, $"{expected.Path} Skills must not be null.");
                Assert.AreEqual(expected.SkillCount, enemy.Skills.Length, $"Unexpected skill count on {expected.Path}");
                Assert.IsNotEmpty(enemy.Skills, $"{expected.Path} Skills must not be empty.");

                EnemyData.Skill primary = enemy.Skills[0];
                Assert.AreEqual(expected.PrimaryKind, primary.Kind, $"Unexpected primary skill kind on {expected.Path}");
                Assert.Greater(primary.Damage, 0, $"Primary skill damage must be > 0 on {expected.Path}");
                Assert.AreEqual(expected.PrimaryDamage, primary.Damage, $"Unexpected primary skill damage on {expected.Path}");
                Assert.IsFalse(string.IsNullOrEmpty(primary.ChargeAnim), $"ChargeAnim missing on {expected.Path}");
                Assert.IsFalse(string.IsNullOrEmpty(primary.ExecuteAnim), $"ExecuteAnim missing on {expected.Path}");
            }

            var zombie = UnityEditor.AssetDatabase.LoadAssetAtPath<EnemyData>("Assets/_Project/Features/Enemies/Data/Enemy_Zombie.asset");
            Assert.AreEqual("jump", zombie.Skills[1].DcId);
            Assert.AreEqual(EnemyAttackKind.Lunge, zombie.Skills[1].Kind);
            Assert.AreEqual(20, zombie.Skills[1].Damage);
            Assert.AreEqual(6f, zombie.Skills[1].TravelCells, 0.001f);

            var shield = UnityEditor.AssetDatabase.LoadAssetAtPath<EnemyData>("Assets/_Project/Features/Enemies/Data/Enemy_Shield.asset");
            Assert.IsTrue(shield.HasFrontShield);
            Assert.AreEqual(1f, shield.Skills[0].StunDealt, 0.001f);
            Assert.AreEqual(8f, shield.Skills[0].TravelCells, 0.001f);

            var archer = UnityEditor.AssetDatabase.LoadAssetAtPath<EnemyData>("Assets/_Project/Features/Enemies/Data/Enemy_Archer.asset");
            Assert.IsNotNull(archer.Skills[0].ProjectilePrefab, "Enemy_Archer must preserve ProjectilePrefab reference.");
            Assert.AreEqual(7f, archer.Skills[0].ProjectileSpeed, 0.001f);
            Assert.AreEqual(1, archer.Skills[0].ProjectileCount);

            var grenadier = UnityEditor.AssetDatabase.LoadAssetAtPath<EnemyData>("Assets/_Project/Features/Enemies/Data/Enemy_Grenadier.asset");
            Assert.IsNotNull(grenadier.Skills[0].ProjectilePrefab, "Enemy_Grenadier must preserve ProjectilePrefab reference.");
            Assert.IsNotNull(grenadier.Skills[0].BlastVfx, "Enemy_Grenadier must preserve BlastVfx reference.");
            Assert.AreEqual(3, grenadier.Skills[0].ProjectileCount);
            Assert.AreEqual(1.5f, grenadier.Skills[0].FuseTime, 0.001f);
            Assert.AreEqual(2.9f, grenadier.Skills[0].BlastRadiusCells, 0.001f);

            var sword = UnityEditor.AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/_Project/Features/Combat/Data/Weapon_StartSword.asset");
            Assert.IsNotNull(sword, "Weapon_StartSword.asset must exist.");
            Assert.AreEqual(3, sword.ComboLength, "Starter sword must deserialize 3 strikes.");

            WeaponData.Strike strike1 = sword.GetStrike(0);
            Assert.AreEqual("AttackA", strike1.AnimState);
            Assert.AreEqual(25, strike1.Damage);
            Assert.AreEqual(5, strike1.HitFrame);
            Assert.AreEqual(1.4f, strike1.AnimSpeed, 0.001f);
            Assert.AreEqual(2.9f, strike1.RangeWidthCells, 0.001f);
            Assert.AreEqual(5.2f, strike1.Knockback, 0.001f);
            Assert.IsFalse(strike1.CanCrit);
            Assert.AreEqual(0f, strike1.Stun, 0.001f);
            Assert.IsNotNull(strike1.SwingVfx);

            WeaponData.Strike strike2 = sword.GetStrike(1);
            Assert.AreEqual("AttackB", strike2.AnimState);
            Assert.AreEqual(30, strike2.Damage);
            Assert.IsFalse(strike2.CanCrit);
            Assert.AreEqual(0f, strike2.Stun, 0.001f);
            Assert.IsNotNull(strike2.SwingVfx);

            WeaponData.Strike strike3 = sword.GetStrike(2);
            Assert.AreEqual("AttackC", strike3.AnimState);
            Assert.AreEqual(45, strike3.Damage);
            Assert.AreEqual(9, strike3.HitFrame);
            Assert.AreEqual(1.05f, strike3.AnimSpeed, 0.001f);
            Assert.AreEqual(3.85f, strike3.RangeWidthCells, 0.001f);
            Assert.AreEqual(2.7f, strike3.RangeHeightCells, 0.001f);
            Assert.AreEqual(10.5f, strike3.Knockback, 0.001f);
            Assert.IsTrue(strike3.CanCrit, "Starter sword strike 3 must preserve CanCrit == true.");
            Assert.AreEqual(0f, strike3.Stun, 0.001f, "Starter sword strike 3 must keep Stun == 0f.");
            Assert.IsNotNull(strike3.SwingVfx);

            var bow = UnityEditor.AssetDatabase.LoadAssetAtPath<BowWeaponData>("Assets/_Project/Features/Combat/Data/Bow_StartBow.asset");
            Assert.IsNotNull(bow, "Bow_StartBow.asset must exist.");
            Assert.AreEqual(3, bow.ShotCount, "Bow_StartBow must deserialize 3 shots.");
            Assert.IsTrue(bow.IsValid, "Bow_StartBow deserialized shot fields must satisfy IsValid.");
            Assert.AreEqual(35, bow.GetShot(0).Damage);
            Assert.AreEqual(40, bow.GetShot(1).Damage);
            Assert.AreEqual(60, bow.GetShot(2).Damage);
            Assert.AreEqual(0.4f, bow.GetShot(2).ChargeTime, 0.001f);
            Assert.AreEqual(2.5f, bow.GetShot(2).AnimationSpeed, 0.001f);
        }

        [Test]
        public void TryAdvanceStage_LinearThreeStageFlow_PreservesOriginAndArrivalCinematicId()
        {
            var snapshot = new PlayerController.RunProgress(
                new PlayerRunStats.Progress(2, 3, 4, 64),
                new PlayerWeaponLoadout.Progress(true, true, PlayerWeaponSlot.Bow));
            var deadSnapshot = new PlayerController.RunProgress(
                new PlayerRunStats.Progress(1, 1, 1, 0),
                new PlayerWeaponLoadout.Progress(true, false, PlayerWeaponSlot.Sword));

            Assert.IsTrue(RunSession.TryGetNextStage(RunSession.FirstStagePath, out string nextFromFirst));
            Assert.AreEqual(RunSession.SecondStagePath, nextFromFirst);
            Assert.IsTrue(RunSession.TryGetNextStage(RunSession.SecondStagePath, out string nextFromSecond));
            Assert.AreEqual(RunSession.ThirdStagePath, nextFromSecond);
            Assert.IsFalse(RunSession.TryGetNextStage(RunSession.ThirdStagePath, out string nextFromThird));
            Assert.IsNull(nextFromThird);

            // Stage 1 -> Stage 2
            Assert.IsTrue(RunSession.TryAdvanceStage(RunSession.FirstStagePath, RunSession.FirstStagePath, snapshot));
            Assert.IsFalse(RunSession.TryAdvanceStage(RunSession.FirstStagePath, RunSession.FirstStagePath, snapshot),
                "Duplicate TryAdvanceStage while payload is pending must fail.");

            RunSession.StageContinuationPayload? stageTwoPayload = RunSession.TakeContinuationPayload(RunSession.SecondStagePath);
            Assert.IsTrue(stageTwoPayload.HasValue);
            Assert.AreEqual(RunSession.FirstStagePath, stageTwoPayload.Value.OriginScenePath);
            Assert.AreEqual(RunSession.SecondStagePath, stageTwoPayload.Value.TargetScenePath);
            Assert.IsNull(stageTwoPayload.Value.ArrivalCinematicId);
            Assert.AreEqual(64, stageTwoPayload.Value.Progress.Stats.CurrentHealth);
            Assert.AreEqual(PlayerWeaponSlot.Bow, stageTwoPayload.Value.Progress.Weapons.Equipped);
            Assert.IsFalse(RunSession.TakeContinuationPayload(RunSession.SecondStagePath).HasValue,
                "Continuation payload must be consumed once.");

            // Stage 2 -> Stage 3 preserving Stage 1 origin and arrival cinematic id
            Assert.IsTrue(RunSession.TryAdvanceStage(
                RunSession.SecondStagePath,
                RunSession.FirstStagePath,
                snapshot,
                "EnterDeathArena"));
            RunSession.StageContinuationPayload? stageThreePayload = RunSession.TakeContinuationPayload(RunSession.ThirdStagePath);
            Assert.IsTrue(stageThreePayload.HasValue);
            Assert.AreEqual(RunSession.FirstStagePath, stageThreePayload.Value.OriginScenePath);
            Assert.AreEqual(RunSession.ThirdStagePath, stageThreePayload.Value.TargetScenePath);
            Assert.AreEqual("EnterDeathArena", stageThreePayload.Value.ArrivalCinematicId);
            Assert.AreEqual(64, stageThreePayload.Value.Progress.Stats.CurrentHealth);

            // Stage 3 has no next stage; dead progress must also be rejected
            Assert.IsFalse(RunSession.TryAdvanceStage(RunSession.ThirdStagePath, RunSession.FirstStagePath, snapshot, "EnterDeathArena"));
            Assert.IsFalse(RunSession.TryAdvanceStage(RunSession.SecondStagePath, RunSession.SecondStagePath, deadSnapshot, "EnterDeathArena"));

            // Wrong scene clears pending payload
            Assert.IsTrue(RunSession.TryAdvanceStage(RunSession.SecondStagePath, RunSession.SecondStagePath, snapshot, "EnterDeathArena"));
            Assert.IsFalse(RunSession.TakeContinuationPayload(RunSession.SecondStagePath).HasValue);
            Assert.IsFalse(RunSession.TakeContinuationPayload(RunSession.ThirdStagePath).HasValue,
                "Mismatched scene consumption must clear pending payload.");

            // Explicit ClearContinuation clears cleanly
            Assert.IsTrue(RunSession.TryAdvanceStage(RunSession.SecondStagePath, RunSession.SecondStagePath, snapshot, "EnterDeathArena"));
            RunSession.ClearContinuation();
            Assert.IsFalse(RunSession.TakeContinuationPayload(RunSession.ThirdStagePath).HasValue);
        }

        [Test]
        public void RestartScenePath_FollowsRunOriginAcrossAllThreeRoutes()
        {
            var executionOrder = (DefaultExecutionOrder)Attribute.GetCustomAttribute(
                typeof(RunSession),
                typeof(DefaultExecutionOrder));
            Assert.IsNotNull(executionOrder, "RunSession must declare [DefaultExecutionOrder(-50)].");
            Assert.AreEqual(-50, executionOrder.order);

            var snapshot = new PlayerController.RunProgress(
                new PlayerRunStats.Progress(1, 2, 1, 72),
                new PlayerWeaponLoadout.Progress(true, true, PlayerWeaponSlot.Sword));
            var getRestartIndex = typeof(RunSceneRestart).GetMethod(
                "GetRestartSceneIndex",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(getRestartIndex);

            try
            {
                // Route 1: Stage 1 -> Stage 2 -> Stage 3 retries to Stage 1
                Assert.IsTrue(RunSession.TryStageContinuation(RunSession.FirstStagePath, snapshot));
                var stage2Go = new GameObject("Stage2From1");
                stage2Go.transform.SetParent(_root.transform);
                var stage2Run = stage2Go.AddComponent<RunSession>();
                stage2Run.InitializeForScene(RunSession.SecondStagePath);
                Assert.AreEqual(RunSession.FirstStagePath, stage2Run.RunOriginScenePath);
                Assert.AreEqual(RunSession.FirstStagePath, stage2Run.RestartScenePath);
                Assert.IsTrue(stage2Run.ContinuedFromFirstStage);
                Assert.IsNull(stage2Run.IncomingArrivalCinematicId);

                Assert.IsTrue(RunSession.TryAdvanceStage(
                    RunSession.SecondStagePath,
                    stage2Run.RestartScenePath,
                    snapshot,
                    "EnterDeathArena"));
                var stage3From1Go = new GameObject("Stage3From1");
                stage3From1Go.transform.SetParent(_root.transform);
                var stage3From1Run = stage3From1Go.AddComponent<RunSession>();
                var stage3From1Restart = stage3From1Go.AddComponent<RunSceneRestart>();
                stage3From1Run.InitializeForScene(RunSession.ThirdStagePath);
                Assert.AreEqual(RunSession.FirstStagePath, stage3From1Run.RunOriginScenePath);
                Assert.AreEqual(RunSession.FirstStagePath, stage3From1Run.RestartScenePath);
                Assert.IsTrue(stage3From1Run.ContinuedFromFirstStage);
                Assert.AreEqual("EnterDeathArena", stage3From1Run.IncomingArrivalCinematicId);
                Assert.AreEqual(
                    UnityEngine.SceneManagement.SceneUtility.GetBuildIndexByScenePath(RunSession.FirstStagePath),
                    (int)getRestartIndex.Invoke(stage3From1Restart, null));

                // Route 2: Stage 2 -> Stage 3 retries to Stage 2
                var directStage2Go = new GameObject("DirectStage2");
                directStage2Go.transform.SetParent(_root.transform);
                var directStage2Run = directStage2Go.AddComponent<RunSession>();
                directStage2Run.InitializeForScene(RunSession.SecondStagePath);
                Assert.AreEqual(RunSession.SecondStagePath, directStage2Run.RunOriginScenePath);
                Assert.AreEqual(RunSession.SecondStagePath, directStage2Run.RestartScenePath);
                Assert.IsFalse(directStage2Run.ContinuedFromFirstStage);

                Assert.IsTrue(RunSession.TryAdvanceStage(
                    RunSession.SecondStagePath,
                    directStage2Run.RestartScenePath,
                    snapshot,
                    "EnterDeathArena"));
                var stage3From2Go = new GameObject("Stage3From2");
                stage3From2Go.transform.SetParent(_root.transform);
                var stage3From2Run = stage3From2Go.AddComponent<RunSession>();
                var stage3From2Restart = stage3From2Go.AddComponent<RunSceneRestart>();
                stage3From2Run.InitializeForScene(RunSession.ThirdStagePath);
                Assert.AreEqual(RunSession.SecondStagePath, stage3From2Run.RunOriginScenePath);
                Assert.AreEqual(RunSession.SecondStagePath, stage3From2Run.RestartScenePath);
                Assert.IsFalse(stage3From2Run.ContinuedFromFirstStage);
                Assert.AreEqual("EnterDeathArena", stage3From2Run.IncomingArrivalCinematicId);
                Assert.AreEqual(
                    UnityEngine.SceneManagement.SceneUtility.GetBuildIndexByScenePath(RunSession.SecondStagePath),
                    (int)getRestartIndex.Invoke(stage3From2Restart, null));

                // Route 3: Direct DeathArena play skips arrival cinematic and retries to DeathArena
                var directStage3Go = new GameObject("DirectStage3");
                directStage3Go.transform.SetParent(_root.transform);
                var directStage3Run = directStage3Go.AddComponent<RunSession>();
                directStage3Run.InitializeForScene(RunSession.ThirdStagePath);
                Assert.AreEqual(RunSession.ThirdStagePath, directStage3Run.RunOriginScenePath);
                Assert.AreEqual(RunSession.ThirdStagePath, directStage3Run.RestartScenePath);
                Assert.IsFalse(directStage3Run.ContinuedFromFirstStage);
                Assert.IsNull(directStage3Run.IncomingArrivalCinematicId);

                // Missing destination player during Start() resets origin, arrival cinematic, and Wallet
                Wallet.Reset();
                Wallet.AddGold(42);
                Assert.IsTrue(RunSession.TryAdvanceStage(
                    RunSession.SecondStagePath,
                    RunSession.FirstStagePath,
                    snapshot,
                    "EnterDeathArena"));
                var orphanGo = new GameObject("OrphanStage3");
                orphanGo.transform.SetParent(_root.transform);
                var orphanRun = orphanGo.AddComponent<RunSession>();
                orphanRun.InitializeForScene(RunSession.ThirdStagePath);
                Assert.AreEqual(42, Wallet.Gold);

                InvokePrivateMethod(orphanRun, "Start");
                Assert.AreEqual(RunSession.ThirdStagePath, orphanRun.RunOriginScenePath);
                Assert.AreEqual(RunSession.ThirdStagePath, orphanRun.RestartScenePath);
                Assert.IsNull(orphanRun.IncomingArrivalCinematicId);
                Assert.IsFalse(orphanRun.ContinuedFromFirstStage);
                Assert.AreEqual(0, Wallet.Gold);
            }
            finally
            {
                Wallet.Reset();
            }
        }

        [Test]
        public void LevelExitTrigger_CustomTransitionHandler_InterceptsOrFallsBackToCompleteRun()
        {
            var onTriggerEnter = typeof(LevelExitTrigger).GetMethod(
                "OnTriggerEnter2D",
                BindingFlags.Instance | BindingFlags.NonPublic);
            var onTriggerExit = typeof(LevelExitTrigger).GetMethod(
                "OnTriggerExit2D",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(onTriggerEnter);
            Assert.IsNotNull(onTriggerExit);

            var healthGo = new GameObject("ExitTestPlayerHealth");
            healthGo.transform.SetParent(_root.transform);
            var health = healthGo.AddComponent<Health>();
            health.RestoreFull();

            var runGo = new GameObject("ExitTestRunSession");
            runGo.transform.SetParent(_root.transform);
            var run = runGo.AddComponent<RunSession>();
            SetPrivateField(run, "_playerHealth", health);
            InvokePrivateMethod(run, "OnEnable");

            var exitGo = new GameObject("ExitDoorTrigger");
            exitGo.transform.SetParent(_root.transform);
            var trigger = exitGo.AddComponent<LevelExitTrigger>();
            Assert.IsFalse(trigger.RequireExplicitInteract,
                "Synthetic LevelExitTrigger must default RequireExplicitInteract to false for BossDeath DAExit compatibility.");
            trigger.SetRequireExplicitInteract(true);
            Assert.IsTrue(trigger.RequireExplicitInteract);
            trigger.Configure(run);

            var nonPlayerGo = new GameObject("NonPlayerCollider");
            nonPlayerGo.transform.SetParent(_root.transform);
            nonPlayerGo.layer = 0;
            var nonPlayerCol = nonPlayerGo.AddComponent<BoxCollider2D>();

            var playerColGo = new GameObject("PlayerCollider");
            playerColGo.transform.SetParent(_root.transform);
            playerColGo.layer = 7;
            var playerCol = playerColGo.AddComponent<BoxCollider2D>();

            try
            {
                int interceptCalls = 0;
                RunSession observedSession = null;
                Func<RunSession, bool> interceptHandler = session =>
                {
                    interceptCalls++;
                    observedSession = session;
                    return true;
                };

                trigger.SetCustomTransitionHandler(interceptHandler);
                Assert.AreSame(interceptHandler, trigger.CustomTransitionHandler);

                // Non-player colliders must be ignored and must not allow TryTriggerExit.
                onTriggerEnter.Invoke(trigger, new object[] { nonPlayerCol });
                Assert.IsFalse(trigger.PlayerInside);
                Assert.IsFalse(trigger.TryTriggerExit());
                Assert.AreEqual(0, interceptCalls);
                Assert.IsFalse(run.IsCompleted);

                // Touching the exit door must NEVER auto-complete; explicit Interact (TryTriggerExit) is required.
                onTriggerEnter.Invoke(trigger, new object[] { playerCol });
                Assert.IsTrue(trigger.PlayerInside);
                Assert.AreEqual(0, interceptCalls, "OnTriggerEnter2D must not auto-invoke CustomTransitionHandler.");
                Assert.IsFalse(run.IsCompleted, "OnTriggerEnter2D must not auto-complete the run.");

                // Handler returning true intercepts without completing the run on explicit TryTriggerExit.
                Assert.IsTrue(trigger.TryTriggerExit(), "Explicit TryTriggerExit while inside must invoke handler.");
                Assert.AreEqual(1, interceptCalls);
                Assert.AreSame(run, observedSession);
                Assert.IsFalse(run.IsCompleted, "Returning true from CustomTransitionHandler must intercept CompleteRun.");

                // Leaving the trigger blocks TryTriggerExit until the player re-enters.
                onTriggerExit.Invoke(trigger, new object[] { playerCol });
                Assert.IsFalse(trigger.PlayerInside);
                Assert.IsFalse(trigger.TryTriggerExit(), "TryTriggerExit outside trigger must return false.");
                Assert.AreEqual(1, interceptCalls);

                // Re-enter and verify handler returning false falls back to CompleteRun().
                onTriggerEnter.Invoke(trigger, new object[] { playerCol });
                int fallbackCalls = 0;
                trigger.SetCustomTransitionHandler(_ =>
                {
                    fallbackCalls++;
                    return false;
                });
                Assert.IsTrue(trigger.TryTriggerExit(), "Fallback to CompleteRun must return true.");
                Assert.AreEqual(1, fallbackCalls);
                Assert.IsTrue(run.IsCompleted, "Returning false from CustomTransitionHandler must fall back to CompleteRun.");

                // Clearing handler restores default CompleteRun() behavior on explicit Interact for a fresh session.
                var freshHealthGo = new GameObject("FreshExitHealth");
                freshHealthGo.transform.SetParent(_root.transform);
                var freshHealth = freshHealthGo.AddComponent<Health>();
                freshHealth.RestoreFull();

                var freshRunGo = new GameObject("FreshExitRun");
                freshRunGo.transform.SetParent(_root.transform);
                var freshRun = freshRunGo.AddComponent<RunSession>();
                SetPrivateField(freshRun, "_playerHealth", freshHealth);
                InvokePrivateMethod(freshRun, "OnEnable");

                try
                {
                    onTriggerExit.Invoke(trigger, new object[] { playerCol });
                    trigger.Configure(freshRun);
                    trigger.SetCustomTransitionHandler(null);
                    Assert.IsNull(trigger.CustomTransitionHandler);

                    onTriggerEnter.Invoke(trigger, new object[] { playerCol });
                    Assert.IsFalse(freshRun.IsCompleted, "OnTriggerEnter2D alone must not complete fresh session when RequireExplicitInteract is true.");
                    Assert.IsTrue(trigger.TryTriggerExit(), "Explicit TryTriggerExit with null handler must complete run.");
                    Assert.IsTrue(freshRun.IsCompleted, "Null CustomTransitionHandler must invoke CompleteRun directly on TryTriggerExit.");

                    // Default opt-out parity (BossDeath DAExit): RequireExplicitInteract == false still completes on OnTriggerEnter2D.
                    var autoHealth = new GameObject("AutoExitHealth").AddComponent<Health>();
                    autoHealth.transform.SetParent(_root.transform);
                    autoHealth.RestoreFull();
                    var autoRun = new GameObject("AutoExitRun").AddComponent<RunSession>();
                    autoRun.transform.SetParent(_root.transform);
                    SetPrivateField(autoRun, "_playerHealth", autoHealth);
                    InvokePrivateMethod(autoRun, "OnEnable");
                    var autoTrigger = new GameObject("AutoExitDoor").AddComponent<LevelExitTrigger>();
                    autoTrigger.transform.SetParent(_root.transform);
                    autoTrigger.Configure(autoRun);
                    try
                    {
                        Assert.IsFalse(autoTrigger.RequireExplicitInteract);
                        onTriggerEnter.Invoke(autoTrigger, new object[] { playerCol });
                        Assert.IsTrue(autoRun.IsCompleted,
                            "Default LevelExitTrigger (RequireExplicitInteract == false) must preserve instant OnTriggerEnter2D completion for BossDeath DAExit.");
                    }
                    finally
                    {
                        InvokePrivateMethod(autoRun, "OnDisable");
                    }
                }
                finally
                {
                    InvokePrivateMethod(freshRun, "OnDisable");
                }
            }
            finally
            {
                InvokePrivateMethod(run, "OnDisable");
            }
        }

        [Test]
        public void DefeatScreen_ConfigureVictoryCopy_OverridesVictoryOnlyAndPreservesDefaults()
        {
            Assert.AreEqual("Lượt chơi kết thúc", DefeatScreen.DefeatHeadingText);
            Assert.AreEqual("Quay lại điểm xuất phát để bắt đầu lượt mới.", DefeatScreen.DefeatDescriptionText);
            Assert.AreEqual("Hoàn thành màn!", DefeatScreen.VictoryHeadingText);
            Assert.AreEqual(
                "Bạn đã vượt qua khu giam giữ. Chọn Chơi lại để bắt đầu lượt mới.",
                DefeatScreen.VictoryDescriptionText);

            const string bossHeading = "Tử Thần gục ngã!";
            const string bossDescription = "Bạn đã hạ gục Death (Phase 1). Chọn Chơi lại để bắt đầu lượt mới.";

            // Victory path uses configured overrides
            var victoryHealth = new GameObject("VictoryHealth").AddComponent<Health>();
            victoryHealth.transform.SetParent(_root.transform);
            victoryHealth.RestoreFull();
            var victoryRun = new GameObject("VictoryRun").AddComponent<RunSession>();
            victoryRun.transform.SetParent(_root.transform);
            SetPrivateField(victoryRun, "_playerHealth", victoryHealth);
            InvokePrivateMethod(victoryRun, "OnEnable");

            var victoryPanel = new GameObject("VictoryPanel");
            victoryPanel.transform.SetParent(_root.transform);
            victoryPanel.SetActive(false);
            var victoryHeading = new GameObject("Heading", typeof(RectTransform)).AddComponent<Text>();
            victoryHeading.transform.SetParent(victoryPanel.transform);
            var victoryDescription = new GameObject("Description", typeof(RectTransform)).AddComponent<Text>();
            victoryDescription.transform.SetParent(victoryPanel.transform);
            var victoryRetry = new GameObject("Retry", typeof(RectTransform)).AddComponent<Button>();
            victoryRetry.transform.SetParent(victoryPanel.transform);

            var victoryScreen = new GameObject("VictoryDefeatScreen").AddComponent<DefeatScreen>();
            victoryScreen.transform.SetParent(_root.transform);
            SetPrivateField(victoryScreen, "_run", victoryRun);
            SetPrivateField(victoryScreen, "_panel", victoryPanel);
            SetPrivateField(victoryScreen, "_retry", victoryRetry);
            SetPrivateField(victoryScreen, "_heading", victoryHeading);
            SetPrivateField(victoryScreen, "_description", victoryDescription);
            SetPrivateField(victoryScreen, "_revealDelay", 0.2f);
            victoryScreen.ConfigureVictoryCopy(bossHeading, bossDescription);
            InvokePrivateMethod(victoryScreen, "OnEnable");

            try
            {
                Assert.IsTrue(victoryRun.CompleteRun());
                Assert.IsTrue(victoryPanel.activeSelf);
                Assert.AreEqual(bossHeading, victoryHeading.text);
                Assert.AreEqual(bossDescription, victoryDescription.text);
            }
            finally
            {
                InvokePrivateMethod(victoryScreen, "OnDisable");
                InvokePrivateMethod(victoryRun, "OnDisable");
            }

            // Defeat path ignores victory overrides and uses default Defeat constants
            var defeatHealth = new GameObject("DefeatHealth").AddComponent<Health>();
            defeatHealth.transform.SetParent(_root.transform);
            defeatHealth.RestoreFull();
            var defeatRun = new GameObject("DefeatRun").AddComponent<RunSession>();
            defeatRun.transform.SetParent(_root.transform);
            SetPrivateField(defeatRun, "_playerHealth", defeatHealth);
            InvokePrivateMethod(defeatRun, "OnEnable");

            var defeatPanel = new GameObject("DefeatPanel");
            defeatPanel.transform.SetParent(_root.transform);
            defeatPanel.SetActive(false);
            var defeatHeading = new GameObject("DefeatHeading", typeof(RectTransform)).AddComponent<Text>();
            defeatHeading.transform.SetParent(defeatPanel.transform);
            var defeatDescription = new GameObject("DefeatDescription", typeof(RectTransform)).AddComponent<Text>();
            defeatDescription.transform.SetParent(defeatPanel.transform);
            var defeatRetry = new GameObject("DefeatRetry", typeof(RectTransform)).AddComponent<Button>();
            defeatRetry.transform.SetParent(defeatPanel.transform);

            var defeatScreen = new GameObject("DefeatOnlyScreen").AddComponent<DefeatScreen>();
            defeatScreen.transform.SetParent(_root.transform);
            SetPrivateField(defeatScreen, "_run", defeatRun);
            SetPrivateField(defeatScreen, "_panel", defeatPanel);
            SetPrivateField(defeatScreen, "_retry", defeatRetry);
            SetPrivateField(defeatScreen, "_heading", defeatHeading);
            SetPrivateField(defeatScreen, "_description", defeatDescription);
            SetPrivateField(defeatScreen, "_revealDelay", 0.2f);
            defeatScreen.ConfigureVictoryCopy(bossHeading, bossDescription);
            InvokePrivateMethod(defeatScreen, "OnEnable");

            try
            {
                defeatHealth.TakeDamage(new DamageInfo(999, 1, 0f, 0f, false, _root));
                defeatScreen.TickUnscaled(0.25f);
                Assert.IsTrue(defeatPanel.activeSelf);
                Assert.AreEqual(DefeatScreen.DefeatHeadingText, defeatHeading.text);
                Assert.AreEqual(DefeatScreen.DefeatDescriptionText, defeatDescription.text);
            }
            finally
            {
                InvokePrivateMethod(defeatScreen, "OnDisable");
                InvokePrivateMethod(defeatRun, "OnDisable");
            }

            // Null or whitespace overrides fall back to default Victory constants
            var fallbackHealth = new GameObject("FallbackHealth").AddComponent<Health>();
            fallbackHealth.transform.SetParent(_root.transform);
            fallbackHealth.RestoreFull();
            var fallbackRun = new GameObject("FallbackRun").AddComponent<RunSession>();
            fallbackRun.transform.SetParent(_root.transform);
            SetPrivateField(fallbackRun, "_playerHealth", fallbackHealth);
            InvokePrivateMethod(fallbackRun, "OnEnable");

            var fallbackPanel = new GameObject("FallbackPanel");
            fallbackPanel.transform.SetParent(_root.transform);
            fallbackPanel.SetActive(false);
            var fallbackHeading = new GameObject("FallbackHeading", typeof(RectTransform)).AddComponent<Text>();
            fallbackHeading.transform.SetParent(fallbackPanel.transform);
            var fallbackDescription = new GameObject("FallbackDescription", typeof(RectTransform)).AddComponent<Text>();
            fallbackDescription.transform.SetParent(fallbackPanel.transform);
            var fallbackRetry = new GameObject("FallbackRetry", typeof(RectTransform)).AddComponent<Button>();
            fallbackRetry.transform.SetParent(fallbackPanel.transform);

            var fallbackScreen = new GameObject("FallbackScreen").AddComponent<DefeatScreen>();
            fallbackScreen.transform.SetParent(_root.transform);
            SetPrivateField(fallbackScreen, "_run", fallbackRun);
            SetPrivateField(fallbackScreen, "_panel", fallbackPanel);
            SetPrivateField(fallbackScreen, "_retry", fallbackRetry);
            SetPrivateField(fallbackScreen, "_heading", fallbackHeading);
            SetPrivateField(fallbackScreen, "_description", fallbackDescription);
            fallbackScreen.ConfigureVictoryCopy(null, "   ");
            InvokePrivateMethod(fallbackScreen, "OnEnable");

            try
            {
                Assert.IsTrue(fallbackRun.CompleteRun());
                Assert.AreEqual(DefeatScreen.VictoryHeadingText, fallbackHeading.text);
                Assert.AreEqual(DefeatScreen.VictoryDescriptionText, fallbackDescription.text);
            }
            finally
            {
                InvokePrivateMethod(fallbackScreen, "OnDisable");
                InvokePrivateMethod(fallbackRun, "OnDisable");
            }
        }

        [Test]
        public void DarkFantasyHud_SetVisible_TogglesPlayerHudCanvasGroupWithoutAffectingSiblingCanvases()
        {
            var resetStatics = typeof(DarkFantasyHud).GetMethod("ResetStatics", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(resetStatics);
            resetStatics.Invoke(null, null);

            var playerHudCanvasGo = new GameObject("PlayerHUD", typeof(RectTransform), typeof(Canvas));
            playerHudCanvasGo.transform.SetParent(_root.transform, false);

            var healthRoot = new GameObject("Health", typeof(RectTransform));
            healthRoot.transform.SetParent(playerHudCanvasGo.transform, false);
            var trackGo = new GameObject("Track", typeof(RectTransform), typeof(Image));
            trackGo.transform.SetParent(healthRoot.transform, false);
            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(trackGo.transform, false);
            var valueGo = new GameObject("Value", typeof(RectTransform), typeof(Text));
            valueGo.transform.SetParent(healthRoot.transform, false);

            var healthView = healthRoot.AddComponent<HealthBarView>();
            SetPrivateField(healthView, "_fill", fillGo.GetComponent<RectTransform>());
            SetPrivateField(healthView, "_value", valueGo.GetComponent<Text>());

            var defeatCanvasGo = new GameObject("DefeatScreenCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            defeatCanvasGo.transform.SetParent(_root.transform, false);
            var defeatGroup = defeatCanvasGo.GetComponent<CanvasGroup>();
            defeatGroup.alpha = 1f;
            defeatGroup.blocksRaycasts = true;
            defeatGroup.interactable = true;

            var siblingCanvasGo = new GameObject("BossHealthBarCanvas", typeof(RectTransform), typeof(Canvas));
            siblingCanvasGo.transform.SetParent(_root.transform, false);

            try
            {
                // Lazy CanvasGroup resolution works even before DarkFantasyHud.Start() creates s_instance
                DarkFantasyHud.SetVisible(false);

                Assert.IsTrue(playerHudCanvasGo.TryGetComponent(out CanvasGroup hudGroup),
                    "DarkFantasyHud.SetVisible must lazily attach CanvasGroup to PlayerHUD root Canvas.");
                Assert.AreEqual(0f, hudGroup.alpha, 0.0001f);
                Assert.IsFalse(hudGroup.blocksRaycasts);
                Assert.IsFalse(hudGroup.interactable);

                Assert.AreEqual(1f, defeatGroup.alpha, 0.0001f, "Sibling DefeatScreen CanvasGroup must remain visible.");
                Assert.IsTrue(defeatGroup.blocksRaycasts);
                Assert.IsTrue(defeatGroup.interactable);
                Assert.IsNull(siblingCanvasGo.GetComponent<CanvasGroup>(),
                    "Unrelated sibling Canvases must not be modified by DarkFantasyHud.SetVisible.");

                // Fresh Start() resets HUD visibility back to visible and assigns a non-null allowed serif font
                var hudGo = new GameObject("DarkFantasyHud");
                hudGo.transform.SetParent(_root.transform, false);
                var hud = hudGo.AddComponent<DarkFantasyHud>();
                InvokePrivateMethod(hud, "Start");

                Assert.AreEqual(1f, hudGroup.alpha, 0.0001f, "DarkFantasyHud.Start must reset HUD visibility to visible.");
                Assert.IsTrue(hudGroup.blocksRaycasts);
                Assert.IsTrue(hudGroup.interactable);
                Assert.IsNotNull(valueGo.GetComponent<Text>().font);

                // Toggle off and back on with active s_instance
                DarkFantasyHud.SetVisible(false);
                Assert.AreEqual(0f, hudGroup.alpha, 0.0001f);
                Assert.IsFalse(hudGroup.blocksRaycasts);
                Assert.IsFalse(hudGroup.interactable);
                Assert.AreEqual(1f, defeatGroup.alpha, 0.0001f);
                Assert.IsTrue(defeatGroup.blocksRaycasts);
                Assert.IsTrue(defeatGroup.interactable);

                DarkFantasyHud.SetVisible(true);
                Assert.AreEqual(1f, hudGroup.alpha, 0.0001f);
                Assert.IsTrue(hudGroup.blocksRaycasts);
                Assert.IsTrue(hudGroup.interactable);

                // Null-safe when PlayerHUD and DarkFantasyHud are absent
                Object.DestroyImmediate(hudGo);
                Object.DestroyImmediate(playerHudCanvasGo);
                resetStatics.Invoke(null, null);
                Assert.DoesNotThrow(() => DarkFantasyHud.SetVisible(false));
            }
            finally
            {
                resetStatics.Invoke(null, null);
            }
        }

        [Test]
        public void DarkFantasyHud_IsVisibleAndSetCustomFont_TrackVisibilityAndRestyleActiveTextsWithoutDuplicateOrnaments()
        {
            var resetStatics = typeof(DarkFantasyHud).GetMethod("ResetStatics", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(resetStatics);
            resetStatics.Invoke(null, null);

            var playerHudCanvasGo = new GameObject("PlayerHUD_FontTest", typeof(RectTransform), typeof(Canvas));
            playerHudCanvasGo.transform.SetParent(_root.transform, false);

            var healthRoot = new GameObject("Health", typeof(RectTransform));
            healthRoot.transform.SetParent(playerHudCanvasGo.transform, false);
            var trackGo = new GameObject("Track", typeof(RectTransform), typeof(Image));
            trackGo.transform.SetParent(healthRoot.transform, false);
            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(trackGo.transform, false);
            var valueGo = new GameObject("Value", typeof(RectTransform), typeof(Text));
            valueGo.transform.SetParent(healthRoot.transform, false);
            var valueText = valueGo.GetComponent<Text>();

            var healthView = healthRoot.AddComponent<HealthBarView>();
            SetPrivateField(healthView, "_fill", fillGo.GetComponent<RectTransform>());
            SetPrivateField(healthView, "_value", valueText);

            var goldGo = new GameObject("Gold", typeof(RectTransform), typeof(Text));
            goldGo.transform.SetParent(playerHudCanvasGo.transform, false);
            var goldText = goldGo.GetComponent<Text>();
            var goldHud = goldGo.AddComponent<GoldHud>();
            SetPrivateField(goldHud, "_amount", goldText);

            var hudGo = new GameObject("DarkFantasyHud_FontTest");
            hudGo.transform.SetParent(_root.transform, false);
            var hud = hudGo.AddComponent<DarkFantasyHud>();

            var injectedFont = new Font("Cambria");
            var catalog = ScriptableObject.CreateInstance<HudFontCatalog>();

            try
            {
                Assert.IsTrue(DarkFantasyHud.IsVisible, "DarkFantasyHud.IsVisible must default to true.");
                DarkFantasyHud.SetVisible(false);
                Assert.IsFalse(DarkFantasyHud.IsVisible, "DarkFantasyHud.SetVisible(false) must update IsVisible.");

                InvokePrivateMethod(hud, "Start");
                Assert.IsTrue(DarkFantasyHud.IsVisible, "DarkFantasyHud.Start must reset IsVisible to true.");

                int ornamentsBefore = CountNamedDescendants(healthRoot.transform, "Ornament");
                Assert.AreEqual(2, ornamentsBefore);

                DarkFantasyHud.SetCustomFont(injectedFont);
                Assert.AreSame(injectedFont, valueText.font, "SetCustomFont must immediately restyle active health text.");
                Assert.AreSame(injectedFont, goldText.font, "SetCustomFont must immediately restyle active gold text.");
                Assert.AreEqual(ornamentsBefore, CountNamedDescendants(healthRoot.transform, "Ornament"),
                    "SetCustomFont live restyling must not duplicate HUD diamond ornaments.");

                // Explicit SetCustomFont before Start() must not be clobbered by serialized _customSerifFont
                var prefabFallbackFont = new Font("Georgia");
                var preStartHudGo = new GameObject("DarkFantasyHud_PreStartTest");
                preStartHudGo.transform.SetParent(_root.transform, false);
                var preStartHud = preStartHudGo.AddComponent<DarkFantasyHud>();
                SetPrivateField(preStartHud, "_customSerifFont", prefabFallbackFont);
                DarkFantasyHud.SetCustomFont(injectedFont);
                InvokePrivateMethod(preStartHud, "Start");
                Assert.AreSame(injectedFont, valueText.font,
                    "Explicit runtime SetCustomFont must take precedence over serialized _customSerifFont on Start.");
                Object.DestroyImmediate(prefabFallbackFont);

                Assert.IsNotNull(catalog);
                Assert.AreEqual("HudFontCatalog", HudFontCatalog.ResourcePath);
            }
            finally
            {
                Object.DestroyImmediate(catalog);
                Object.DestroyImmediate(injectedFont);
                resetStatics.Invoke(null, null);
            }
        }

        [Test]
        public void RunSession_ThreeStageContinuation_PreservesUpgradedFlaskStateAcrossStage1To2To3()
        {
            var playerPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Project/Features/Player/Prefabs/Player.prefab");
            Assert.IsNotNull(playerPrefab, "Missing Player.prefab");

            GameObject stage1PlayerGo = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(playerPrefab);
            stage1PlayerGo.transform.SetParent(_root.transform, false);
            var stage1Player = stage1PlayerGo.GetComponent<PlayerController>();
            InvokePrivateMethod(stage1Player.Health, "Awake");
            InvokePrivateMethod(stage1Player.GetComponent<PlayerInputReader>(), "Awake");
            InvokePrivateMethod(stage1Player, "Awake");

            // Upgrade in Stage 1 (2/2 -> 3/3) then drink 2 flasks -> 1/3 carried across Stage 1 -> 2 -> 3.
            Assert.IsTrue(stage1Player.Flasks.UpgradeCapacityTo(PlayerFlaskInventory.UpgradedMaxFlasks));
            for (int i = 0; i < 2; i++)
            {
                stage1Player.Health.TakeDamage(new DamageInfo(20, -1, 0f, 0f, false, _root));
                Assert.IsTrue(stage1Player.Flasks.TryStartDrink(false));
                Assert.IsTrue(stage1Player.Flasks.TickDrink(PlayerFlaskInventory.DrinkDurationSeconds));
            }
            Assert.AreEqual(1, stage1Player.Flasks.CurrentFlasks);
            Assert.AreEqual(3, stage1Player.Flasks.MaxFlasks);

            PlayerController.RunProgress stage1Snapshot = stage1Player.CaptureRunProgress();
            Assert.IsTrue(RunSession.TryStageContinuation(RunSession.FirstStagePath, stage1Snapshot));

            GameObject stage2PlayerGo = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(playerPrefab);
            stage2PlayerGo.transform.SetParent(_root.transform, false);
            var stage2Player = stage2PlayerGo.GetComponent<PlayerController>();
            InvokePrivateMethod(stage2Player.Health, "Awake");
            InvokePrivateMethod(stage2Player.GetComponent<PlayerInputReader>(), "Awake");
            InvokePrivateMethod(stage2Player, "Awake");

            var stage2SessionGo = new GameObject("Stage2Session");
            stage2SessionGo.transform.SetParent(_root.transform, false);
            var stage2Session = stage2SessionGo.AddComponent<RunSession>();
            SetPrivateField(stage2Session, "_playerHealth", stage2Player.Health);
            stage2Session.InitializeForScene(RunSession.SecondStagePath);
            InvokePrivateMethod(stage2Session, "Start");

            Assert.AreEqual(1, stage2Player.Flasks.CurrentFlasks);
            Assert.AreEqual(3, stage2Player.Flasks.MaxFlasks);

            // Stage 2 -> Stage 3 (DeathArena) preserves 1/3 flasks.
            Assert.IsTrue(RunSession.TryAdvanceStage(
                RunSession.SecondStagePath,
                stage2Session.RestartScenePath,
                stage2Player.CaptureRunProgress(),
                "EnterDeathArena"));

            GameObject stage3PlayerGo = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(playerPrefab);
            stage3PlayerGo.transform.SetParent(_root.transform, false);
            var stage3Player = stage3PlayerGo.GetComponent<PlayerController>();
            InvokePrivateMethod(stage3Player.Health, "Awake");
            InvokePrivateMethod(stage3Player.GetComponent<PlayerInputReader>(), "Awake");
            InvokePrivateMethod(stage3Player, "Awake");

            var stage3SessionGo = new GameObject("Stage3Session");
            stage3SessionGo.transform.SetParent(_root.transform, false);
            var stage3Session = stage3SessionGo.AddComponent<RunSession>();
            SetPrivateField(stage3Session, "_playerHealth", stage3Player.Health);
            stage3Session.InitializeForScene(RunSession.ThirdStagePath);
            InvokePrivateMethod(stage3Session, "Start");

            Assert.AreEqual(1, stage3Player.Flasks.CurrentFlasks);
            Assert.AreEqual(3, stage3Player.Flasks.MaxFlasks);

            // Negative control: direct DeathArena launch starts with default 2/2 flasks.
            GameObject directPlayerGo = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(playerPrefab);
            directPlayerGo.transform.SetParent(_root.transform, false);
            var directPlayer = directPlayerGo.GetComponent<PlayerController>();
            InvokePrivateMethod(directPlayer.Health, "Awake");
            InvokePrivateMethod(directPlayer.GetComponent<PlayerInputReader>(), "Awake");
            InvokePrivateMethod(directPlayer, "Awake");
            Assert.AreEqual(2, directPlayer.Flasks.CurrentFlasks);
            Assert.AreEqual(2, directPlayer.Flasks.MaxFlasks);
        }

        [Test]
        public void AudioSettingsService_VoSidechainDucking_AppliesMinus4AndMinus3DbAndCompositesWithPauseDucking()
        {
            AudioSettingsService.ResetStaticState();
            AudioSettingsService.ResetDefaults(savePrefs: false);
            try
            {
                Assert.AreEqual(0f, AudioSettingsService.VoDuckNormalized, 1e-5f);
                Assert.AreEqual(1f, AudioSettingsService.GetVoDuckMultiplier(AudioBus.Music), 1e-5f);
                Assert.AreEqual(1f, AudioSettingsService.GetVoDuckMultiplier(AudioBus.Ambience), 1e-5f);
                Assert.AreEqual(1f, AudioSettingsService.GetVoDuckMultiplier(AudioBus.SfxGameplay), 1e-5f);

                AudioSettingsService.SetVoDuckNormalized(1f);
                float expectedMusicVo = AudioSettingsService.DecibelsToLinear(AudioSettingsService.VoMusicDuckDecibels);
                float expectedAmbVo = AudioSettingsService.DecibelsToLinear(AudioSettingsService.VoAmbienceDuckDecibels);

                Assert.AreEqual(1f, AudioSettingsService.VoDuckNormalized, 1e-5f);
                Assert.AreEqual(expectedMusicVo, AudioSettingsService.GetVoDuckMultiplier(AudioBus.Music), 1e-4f);
                Assert.AreEqual(expectedAmbVo, AudioSettingsService.GetVoDuckMultiplier(AudioBus.Ambience), 1e-4f);
                Assert.AreEqual(1f, AudioSettingsService.GetVoDuckMultiplier(AudioBus.SfxGameplay), 1e-5f);
                Assert.AreEqual(1f, AudioSettingsService.GetVoDuckMultiplier(AudioBus.SfxUi), 1e-5f);
                Assert.AreEqual(1f, AudioSettingsService.GetVoDuckMultiplier(AudioBus.Vo), 1e-5f);

                // Composite multiplicatively with Pause ducking.
                AudioSettingsService.SetPauseDucked(true);
                Assert.AreEqual(
                    AudioSettingsService.PauseMusicDuckMultiplier * expectedMusicVo,
                    AudioSettingsService.GetEffectiveLinearGain(AudioBus.Music),
                    1e-4f);
                Assert.AreEqual(
                    AudioSettingsService.PauseAmbienceDuckMultiplier * expectedAmbVo,
                    AudioSettingsService.GetEffectiveLinearGain(AudioBus.Ambience),
                    1e-4f);
                Assert.AreEqual(0f, AudioSettingsService.GetEffectiveLinearGain(AudioBus.SfxGameplay), 1e-5f);

                // Partial ducking + NaN negative control.
                AudioSettingsService.SetPauseDucked(false);
                AudioSettingsService.SetVoDuckNormalized(0.5f);
                Assert.AreEqual(Mathf.Lerp(1f, expectedMusicVo, 0.5f), AudioSettingsService.GetVoDuckMultiplier(AudioBus.Music), 1e-4f);
                AudioSettingsService.SetVoDuckNormalized(float.NaN);
                Assert.AreEqual(0f, AudioSettingsService.VoDuckNormalized, 1e-5f);

                // ResetDefaults and ResetStaticState must clear VO ducking.
                AudioSettingsService.SetVoDuckNormalized(1f);
                AudioSettingsService.ResetDefaults(savePrefs: false);
                Assert.AreEqual(0f, AudioSettingsService.VoDuckNormalized, 1e-5f);

                AudioSettingsService.SetVoDuckNormalized(1f);
                AudioSettingsService.ResetStaticState();
                Assert.AreEqual(0f, AudioSettingsService.VoDuckNormalized, 1e-5f);
            }
            finally
            {
                AudioSettingsService.ResetStaticState();
                AudioSettingsService.ResetDefaults(savePrefs: false);
            }
        }

        [Test]
        public void CameraFollow2D_CombatOrthoMultiplierAndBlinkHysteresis_ZoomSmoothlyAndSuppressLookAheadFlip()
        {
            var targetGo = new GameObject("CameraTarget");
            targetGo.transform.SetParent(_root.transform, false);
            targetGo.transform.position = Vector3.zero;

            var camGo = new GameObject("FollowCam");
            camGo.transform.SetParent(_root.transform, false);
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 7f;
            var follow = camGo.AddComponent<CameraFollow2D>();
            SetPrivateField(follow, "_target", targetGo.transform);
            InvokePrivateMethod(follow, "Awake");
            InvokePrivateMethod(follow, "Start");

            Assert.AreEqual(1f, follow.CombatOrthoMultiplier, 1e-5f);

            // Smooth 1.12x wide combat zoom (7f -> 7.84f).
            follow.SetCombatOrthoMultiplier(1.12f, 0.45f);
            Assert.AreEqual(1.12f, follow.CombatOrthoMultiplier, 1e-5f);
            follow.StepCamera(0.10f);
            Assert.Greater(cam.orthographicSize, 7.0f);
            Assert.Less(cam.orthographicSize, 7.84f);

            for (int i = 0; i < 40; i++)
                follow.StepCamera(0.05f);
            Assert.AreEqual(7.84f, cam.orthographicSize, 0.01f);

            // Instant reset when smoothTime <= 0.
            follow.SetCombatOrthoMultiplier(1f, 0f);
            Assert.AreEqual(1f, follow.CombatOrthoMultiplier, 1e-5f);
            Assert.AreEqual(7f, cam.orthographicSize, 1e-4f);

            // Build positive look-ahead moving right, then trigger Blink hysteresis and reverse quickly left.
            for (int i = 1; i <= 10; i++)
            {
                targetGo.transform.position = new Vector3(i * 0.5f, 0f, 0f);
                follow.StepCamera(0.05f);
            }

            var lookAheadField = typeof(CameraFollow2D).GetField("_lookAheadCurrent", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(lookAheadField);
            float lookAheadBeforeBlink = (float)lookAheadField.GetValue(follow);
            Assert.Greater(lookAheadBeforeBlink, 0.2f);

            follow.NotifyBossBlinkHysteresis(0.22f);
            Assert.IsTrue(follow.IsBlinkHysteresisActive);

            // High-speed opposite X jitter during hysteresis must not flip look-ahead sign.
            targetGo.transform.position += new Vector3(-2.0f, 0f, 0f);
            follow.StepCamera(0.10f);
            Assert.IsTrue(follow.IsBlinkHysteresisActive);
            float lookAheadDuringBlink = (float)lookAheadField.GetValue(follow);
            Assert.AreEqual(lookAheadBeforeBlink, lookAheadDuringBlink, 0.01f,
                "Blink hysteresis must suppress horizontal look-ahead flip chatter.");

            // Once hysteresis window expires, look-ahead resumes tracking leftward movement.
            targetGo.transform.position += new Vector3(-2.0f, 0f, 0f);
            follow.StepCamera(0.15f);
            Assert.IsFalse(follow.IsBlinkHysteresisActive);
            for (int i = 0; i < 12; i++)
            {
                targetGo.transform.position += new Vector3(-0.5f, 0f, 0f);
                follow.StepCamera(0.05f);
            }
            float lookAheadAfterBlink = (float)lookAheadField.GetValue(follow);
            Assert.Less(lookAheadAfterBlink, 0f);
        }

        [Test]
        public void PlayerFlaskHud_RendersChargesUpdatesOnEventsAndNeverUsesBannedLegacyRuntimeFont()
        {
            var playerGo = new GameObject("FlaskHudPlayer");
            playerGo.transform.SetParent(_root.transform, false);
            var health = playerGo.AddComponent<Health>();
            health.Initialize(100, 0f);
            var inventory = new PlayerFlaskInventory(health);

            var hudRoot = new GameObject("PlayerFlaskHud", typeof(RectTransform));
            hudRoot.transform.SetParent(_root.transform, false);

            var slots = new Image[3];
            for (int i = 0; i < 3; i++)
            {
                var slotGo = new GameObject($"Slot_{i}", typeof(RectTransform), typeof(Image));
                slotGo.transform.SetParent(hudRoot.transform, false);
                slots[i] = slotGo.GetComponent<Image>();
            }

            var countText = new GameObject("CountText", typeof(RectTransform)).AddComponent<Text>();
            countText.transform.SetParent(hudRoot.transform, false);
            var keycapText = new GameObject("KeycapText", typeof(RectTransform)).AddComponent<Text>();
            keycapText.transform.SetParent(hudRoot.transform, false);
            var feedbackText = new GameObject("FeedbackText", typeof(RectTransform)).AddComponent<Text>();
            feedbackText.transform.SetParent(hudRoot.transform, false);

            var flaskHud = hudRoot.AddComponent<PlayerFlaskHud>();
            flaskHud.Configure(null, slots, countText, keycapText, feedbackText);
            flaskHud.Bind(inventory);

            // Starts at 2/2: slots 0 & 1 active, slot 2 hidden.
            Assert.AreEqual(2, flaskHud.DisplayedCurrent);
            Assert.AreEqual(2, flaskHud.DisplayedMax);
            Assert.AreEqual(2, flaskHud.ActiveSlotCount);
            Assert.AreEqual("2/2", flaskHud.CurrentCountText);
            Assert.AreEqual("[F]", flaskHud.CurrentKeycapText);
            Assert.IsTrue(slots[0].gameObject.activeSelf);
            Assert.IsTrue(slots[1].gameObject.activeSelf);
            Assert.IsFalse(slots[2].gameObject.activeSelf);

            // ZERO LegacyRuntime.ttf anywhere on PlayerFlaskHud texts.
            Font bannedLegacy = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Assert.IsNotNull(keycapText.font);
            Assert.IsNotNull(countText.font);
            Assert.IsNotNull(feedbackText.font);
            Assert.AreNotSame(bannedLegacy, keycapText.font);
            Assert.AreNotSame(bannedLegacy, countText.font);
            Assert.AreNotSame(bannedLegacy, feedbackText.font);
            Assert.AreNotEqual("Arial", keycapText.font.name);

            // Full HP drink blocked -> FeedbackShown renders "Đầy máu", hides after duration.
            Assert.IsFalse(inventory.TryStartDrink(false));
            Assert.IsTrue(flaskHud.IsFeedbackVisible);
            Assert.AreEqual(PlayerFlaskInventory.FullHealthMessage, flaskHud.CurrentFeedbackText);
            flaskHud.TickFeedback(2.0f);
            Assert.IsFalse(flaskHud.IsFeedbackVisible);
            Assert.AreEqual(string.Empty, flaskHud.CurrentFeedbackText);

            // Take damage and drink 1 flask -> 1/2 active slot.
            Assert.IsTrue(health.TakeDamage(new DamageInfo(35, -1, 0f, 0f, false, _root)));
            Assert.IsTrue(inventory.TryStartDrink(false));
            Assert.IsTrue(inventory.TickDrink(PlayerFlaskInventory.DrinkDurationSeconds));
            Assert.AreEqual(1, flaskHud.DisplayedCurrent);
            Assert.AreEqual(1, flaskHud.ActiveSlotCount);
            Assert.AreEqual("1/2", flaskHud.CurrentCountText);

            // Capacity upgrade -> 3/3 active slots, slot 2 enabled.
            Assert.IsTrue(inventory.UpgradeCapacityTo(PlayerFlaskInventory.UpgradedMaxFlasks));
            Assert.AreEqual(3, flaskHud.DisplayedCurrent);
            Assert.AreEqual(3, flaskHud.DisplayedMax);
            Assert.AreEqual(3, flaskHud.ActiveSlotCount);
            Assert.AreEqual("3/3", flaskHud.CurrentCountText);
            Assert.IsTrue(slots[2].gameObject.activeSelf);

            // DarkFantasyHud integration check (null-safe & styles PlayerFlaskHud cleanly without LegacyRuntime.ttf).
            var darkHudGo = new GameObject("DarkFantasyHud_FlaskTest");
            darkHudGo.transform.SetParent(_root.transform, false);
            var darkHud = darkHudGo.AddComponent<DarkFantasyHud>();
            var resetStatics = typeof(DarkFantasyHud).GetMethod("ResetStatics", BindingFlags.Static | BindingFlags.NonPublic);
            try
            {
                InvokePrivateMethod(darkHud, "Start");
                Assert.AreNotSame(bannedLegacy, keycapText.font);
                Assert.AreNotSame(bannedLegacy, countText.font);
                Assert.AreNotSame(bannedLegacy, feedbackText.font);
            }
            finally
            {
                resetStatics?.Invoke(null, null);
            }
        }

        [Test]
        public void Wave1_HudFontCatalog_LoadsValidSlicedNineSliceFrame()
        {
            try
            {
                Sprite frame = HudFontCatalog.LoadUiFrame9Slice();
                Assert.IsNotNull(frame, "HudFontCatalog.LoadUiFrame9Slice must always return a valid sprite.");
                Assert.GreaterOrEqual(frame.rect.width, 32f, "9-slice UI frame width must be >= 32px.");
                Assert.GreaterOrEqual(frame.rect.height, 32f, "9-slice UI frame height must be >= 32px.");
                Assert.Greater(frame.border.x, 0f, "9-slice left border must be positive.");
                Assert.Greater(frame.border.y, 0f, "9-slice bottom border must be positive.");
                Assert.Greater(frame.border.z, 0f, "9-slice right border must be positive.");
                Assert.Greater(frame.border.w, 0f, "9-slice top border must be positive.");

                var imgGo = new GameObject("NineSliceTestFrame", typeof(RectTransform), typeof(Image));
                imgGo.transform.SetParent(_root.transform, false);
                var img = imgGo.GetComponent<Image>();
                GothicUiChrome.ApplyNineSliceFrame(img, Color.white, pixelsPerUnitMultiplier: 2.78f, raycastTarget: false);

                Assert.AreSame(frame, img.sprite);
                Assert.AreEqual(Image.Type.Sliced, img.type);
                Assert.AreEqual(2.78f, img.pixelsPerUnitMultiplier, 0.001f);
                Assert.AreEqual(Color.white, img.color);
                Assert.IsFalse(img.raycastTarget);

                // Negative control: resetting static cache must cleanly recreate/reload a valid sliced sprite.
                HudFontCatalog.ResetStaticCache();
                Sprite reloaded = HudFontCatalog.LoadUiFrame9Slice();
                Assert.IsNotNull(reloaded, "Reloaded 9-slice sprite after cache reset must not be null.");
                Assert.Greater(reloaded.border.x, 0f);
            }
            finally
            {
                HudFontCatalog.ResetStaticCache();
            }
        }

        [Test]
        public void Wave1_GothicUiChrome_EnforcesZeroDoubleTintAndWcagContrast()
        {
            // Negative control on WCAG luminance helper: identical colors have 1:1 contrast; black vs white has 21:1.
            Assert.AreEqual(1.0f, GothicUiChrome.ComputeContrastRatio(GothicUiChrome.Obsidian, GothicUiChrome.Obsidian), 0.01f);
            Assert.AreEqual(21.0f, GothicUiChrome.ComputeContrastRatio(Color.white, Color.black), 0.05f);

            var variants = new (string name, bool isPrimary, bool isDanger)[]
            {
                ("Standard", false, false),
                ("Primary", true, false),
                ("Danger", false, true),
            };

            Font bannedLegacy = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            for (int i = 0; i < variants.Length; i++)
            {
                var v = variants[i];

                // 1. Pre-corrupted raw button (muddy pre-tinted targetGraphic + illegible dark label) -> must be repaired!
                var rawGo = new GameObject($"RawBtn_{v.name}", typeof(RectTransform), typeof(Image), typeof(Button));
                rawGo.transform.SetParent(_root.transform, false);
                var rawImg = rawGo.GetComponent<Image>();
                rawImg.color = new Color32(42, 34, 48, 255); // Negative-control double-tint trap!
                var rawBtn = rawGo.GetComponent<Button>();
                rawBtn.targetGraphic = rawImg;

                var rawLabelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
                rawLabelGo.transform.SetParent(rawGo.transform, false);
                var rawLabel = rawLabelGo.GetComponent<Text>();
                rawLabel.color = new Color32(18, 16, 20, 255); // Negative-control illegible text!

                GothicUiChrome.ApplyStandardGothicButton(rawBtn, isPrimary: v.isPrimary, isDanger: v.isDanger);

                Assert.AreEqual(Color.white, rawBtn.targetGraphic.color,
                    $"[{v.name}] targetGraphic.color MUST be Color.white to prevent ColorTint double-multiplication.");
                Assert.AreEqual(Selectable.Transition.ColorTint, rawBtn.transition, $"[{v.name}]");

                ColorBlock colors = rawBtn.colors;
                float stateContrast = GothicUiChrome.ComputeContrastRatio(colors.normalColor, colors.highlightedColor);
                float normalTextContrast = GothicUiChrome.ComputeContrastRatio(GothicUiChrome.BoneBright, colors.normalColor);
                float highlightTextContrast = GothicUiChrome.ComputeContrastRatio(GothicUiChrome.BoneBright, colors.highlightedColor);

                Assert.GreaterOrEqual(stateContrast, 3.0f,
                    $"[{v.name}] Normal vs Highlighted contrast ({stateContrast:F2}:1) must be >= 3.0:1.");
                Assert.GreaterOrEqual(normalTextContrast, 4.5f,
                    $"[{v.name}] BoneBright on Normal contrast ({normalTextContrast:F2}:1) must be >= 4.5:1.");
                Assert.GreaterOrEqual(highlightTextContrast, 4.5f,
                    $"[{v.name}] BoneBright on Highlighted contrast ({highlightTextContrast:F2}:1) must be >= 4.5:1.");
                Assert.AreEqual(GothicUiChrome.BoneBright, rawLabel.color,
                    $"[{v.name}] Low-contrast label must be lifted to BoneBright.");

                // 2. Factory-created Gothic button -> zero double tint, sliced frame, curated non-banned font.
                Button built = GothicUiChrome.CreateGothicButton(
                    _root.transform,
                    $"BuiltBtn_{v.name}",
                    v.name,
                    new Vector2(280f, 56f),
                    null,
                    isPrimary: v.isPrimary,
                    isDanger: v.isDanger);

                Assert.AreEqual(Color.white, built.targetGraphic.color, $"[Built/{v.name}] targetGraphic.color == Color.white");
                Image frameImg = built.transform.Find("Frame")?.GetComponent<Image>();
                Assert.IsNotNull(frameImg, $"[Built/{v.name}] missing 9-slice Frame child.");
                Assert.AreEqual(Image.Type.Sliced, frameImg.type, $"[Built/{v.name}] Frame must use Image.Type.Sliced.");

                Text builtLabel = built.transform.Find("Label")?.GetComponent<Text>();
                Assert.IsNotNull(builtLabel);
                Assert.IsNotNull(builtLabel.font);
                Assert.AreNotSame(bannedLegacy, builtLabel.font, $"[Built/{v.name}] must not use LegacyRuntime.ttf.");
                Assert.GreaterOrEqual(
                    GothicUiChrome.ComputeContrastRatio(builtLabel.color, built.colors.normalColor),
                    4.5f,
                    $"[Built/{v.name}] Label contrast on Normal must be >= 4.5:1.");
            }
        }

        [Test]
        public void Wave1_GothicUiChrome_AudioSettingsPane_BindsAllControlsToAudioSettingsService()
        {
            AudioSettingsService.ResetDefaults(savePrefs: false);
            try
            {
                AudioSettingsPanelHandle pane = GothicUiChrome.BuildAudioSettingsPane(_root.transform, "TestAudioSettingsPane");
                Assert.IsNotNull(pane);
                Assert.IsNotNull(pane.Root);
                Assert.IsNotNull(pane.MasterSlider);
                Assert.IsNotNull(pane.MusicSlider);
                Assert.IsNotNull(pane.SfxSlider);
                Assert.IsNotNull(pane.UiSlider);
                Assert.IsNotNull(pane.AmbienceSlider);
                Assert.IsNotNull(pane.MuteToggle);
                Assert.IsNotNull(pane.MonoToggle);
                Assert.IsNotNull(pane.CaptionsToggle);
                Assert.IsNotNull(pane.ResetButton);

                // Mutate every slider and verify live binding into AudioSettingsService.
                pane.MasterSlider.value = 0.72f;
                pane.MusicSlider.value = 0.45f;
                pane.SfxSlider.value = 0.83f;
                pane.UiSlider.value = 0.61f;
                pane.AmbienceSlider.value = 0.34f;

                Assert.AreEqual(0.72f, AudioSettingsService.MasterVolume, 0.001f);
                Assert.AreEqual(0.45f, AudioSettingsService.MusicVolume, 0.001f);
                Assert.AreEqual(0.83f, AudioSettingsService.SfxVolume, 0.001f);
                Assert.AreEqual(0.61f, AudioSettingsService.UiVolume, 0.001f);
                Assert.AreEqual(0.34f, AudioSettingsService.AmbienceVolume, 0.001f);

                // Mutate all accessibility toggles.
                pane.MuteToggle.isOn = true;
                pane.MonoToggle.isOn = true;
                pane.CaptionsToggle.isOn = true;

                Assert.IsTrue(AudioSettingsService.IsMuted);
                Assert.IsTrue(AudioSettingsService.MonoDownmix);
                Assert.IsTrue(AudioSettingsService.CaptionsEnabled);

                // Click Reset Defaults button -> service + UI controls must restore cleanly.
                pane.ResetButton.onClick.Invoke();

                Assert.AreEqual(1f, AudioSettingsService.MasterVolume, 0.001f);
                Assert.AreEqual(1f, AudioSettingsService.MusicVolume, 0.001f);
                Assert.AreEqual(1f, AudioSettingsService.SfxVolume, 0.001f);
                Assert.AreEqual(1f, AudioSettingsService.UiVolume, 0.001f);
                Assert.AreEqual(1f, AudioSettingsService.AmbienceVolume, 0.001f);
                Assert.IsFalse(AudioSettingsService.IsMuted);
                Assert.IsFalse(AudioSettingsService.MonoDownmix);
                Assert.IsFalse(AudioSettingsService.CaptionsEnabled);

                Assert.AreEqual(1f, pane.MasterSlider.value, 0.001f);
                Assert.IsFalse(pane.MuteToggle.isOn);
                Assert.IsFalse(pane.MonoToggle.isOn);
                Assert.IsFalse(pane.CaptionsToggle.isOn);
            }
            finally
            {
                AudioSettingsService.ResetDefaults(savePrefs: true);
            }
        }

        [Test]
        public void Wave1_InputPromptGlyphProvider_SwapsKbmAndGamepad_AndGuardsUiCancelFrame()
        {
            InputPromptGlyphProvider.ResetForDomainReload();
            int deviceChangeCalls = 0;
            bool lastReportedGamepad = false;
            Action<bool> handler = isGamepad =>
            {
                deviceChangeCalls++;
                lastReportedGamepad = isGamepad;
            };

            try
            {
                InputPromptGlyphProvider.DeviceChanged += handler;

                // Default KBM state.
                Assert.IsFalse(InputPromptGlyphProvider.IsGamepadActive);
                Assert.AreEqual("E", InputPromptGlyphProvider.GetKeyLabel(PromptAction.Interact));
                Assert.AreEqual("[E]", InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Interact));
                Assert.AreEqual("F", InputPromptGlyphProvider.GetKeyLabel(PromptAction.Flask));
                Assert.AreEqual("Tab", InputPromptGlyphProvider.GetKeyLabel(PromptAction.Map));
                Assert.AreEqual("Esc", InputPromptGlyphProvider.GetKeyLabel(PromptAction.Cancel));

                // Switch to Gamepad -> fires DeviceChanged once and swaps all prompts.
                InputPromptGlyphProvider.SetGamepadActiveForTests(true);
                Assert.IsTrue(InputPromptGlyphProvider.IsGamepadActive);
                Assert.AreEqual(1, deviceChangeCalls);
                Assert.IsTrue(lastReportedGamepad);
                Assert.AreEqual("Y", InputPromptGlyphProvider.GetKeyLabel(PromptAction.Interact));
                Assert.AreEqual("[Y]", InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Interact));
                Assert.AreEqual("LB", InputPromptGlyphProvider.GetKeyLabel(PromptAction.Flask));
                Assert.AreEqual("View", InputPromptGlyphProvider.GetKeyLabel(PromptAction.Map));
                Assert.AreEqual("A", InputPromptGlyphProvider.GetKeyLabel(PromptAction.Confirm));
                Assert.AreEqual("B", InputPromptGlyphProvider.GetKeyLabel(PromptAction.Cancel));

                // Negative control: redundant same-device set must NOT re-fire DeviceChanged.
                InputPromptGlyphProvider.SetGamepadActiveForTests(true);
                Assert.AreEqual(1, deviceChangeCalls, "Setting identical device family must not double-fire DeviceChanged.");

                // Switch back to KBM.
                InputPromptGlyphProvider.SetGamepadActiveForTests(false);
                Assert.IsFalse(InputPromptGlyphProvider.IsGamepadActive);
                Assert.AreEqual(2, deviceChangeCalls);
                Assert.IsFalse(lastReportedGamepad);
                Assert.AreEqual("[E]", InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Interact));

                // UI Cancel per-frame consumption guard (Negative control before -> Positive after).
                Assert.IsFalse(InputPromptGlyphProvider.WasUiCancelConsumedThisFrame());
                InputPromptGlyphProvider.ConsumeUiCancelFrame();
                Assert.IsTrue(InputPromptGlyphProvider.WasUiCancelConsumedThisFrame());
                Assert.AreEqual(Time.frameCount, InputPromptGlyphProvider.LastUiCancelFrame);
            }
            finally
            {
                InputPromptGlyphProvider.DeviceChanged -= handler;
                InputPromptGlyphProvider.ResetForDomainReload();
            }
        }

        [Test]
        public void Wave1_MenuFocusGuard_RestoresNullSelection_WithoutDroppingFocus()
        {
            EventSystem previousEventSystem = EventSystem.current;
            EventSystem eventSystem = null;
            try
            {
                var esGo = new GameObject("FocusGuardTestEventSystem");
                esGo.transform.SetParent(_root.transform, false);
                eventSystem = esGo.AddComponent<EventSystem>();
                InvokePrivateMethod(eventSystem, "OnEnable");
                EventSystem.current = eventSystem;

                var panelGo = new GameObject("FocusGuardMenuPanel", typeof(RectTransform));
                panelGo.transform.SetParent(_root.transform, false);

                Button btnA = GothicUiChrome.CreateGothicButton(panelGo.transform, "BtnA", "A", new Vector2(200f, 48f), null);
                Button btnB = GothicUiChrome.CreateGothicButton(panelGo.transform, "BtnB", "B", new Vector2(200f, 48f), null);

                MenuFocusGuard guard = MenuFocusGuard.Attach(panelGo, btnA);
                Assert.IsNotNull(guard);
                Assert.AreSame(btnA, guard.DefaultSelection);
                Assert.AreSame(btnA.gameObject, eventSystem.currentSelectedGameObject,
                    "Attaching MenuFocusGuard must immediately select the default button.");

                // Move focus to BtnB and tick LateUpdate so MenuFocusGuard tracks BtnB as last valid selectable.
                eventSystem.SetSelectedGameObject(btnB.gameObject);
                InvokePrivateMethod(guard, "LateUpdate");
                Assert.AreSame(btnB, guard.LastValidSelectable);

                // Drop selection to null (e.g. background click) -> must restore BtnB without losing focus.
                eventSystem.SetSelectedGameObject(null);
                InvokePrivateMethod(guard, "LateUpdate");
                Assert.AreSame(btnB.gameObject, eventSystem.currentSelectedGameObject,
                    "MenuFocusGuard must restore last valid selectable when selection drops to null.");

                // Negative control: disable BtnB and drop selection -> must fall back cleanly to DefaultSelection (BtnA).
                btnB.interactable = false;
                eventSystem.SetSelectedGameObject(null);
                InvokePrivateMethod(guard, "LateUpdate");
                Assert.AreSame(btnA.gameObject, eventSystem.currentSelectedGameObject,
                    "MenuFocusGuard must fall back to DefaultSelection when last selectable becomes non-interactable.");
            }
            finally
            {
                if (eventSystem != null)
                    InvokePrivateMethod(eventSystem, "OnDisable");
                if (previousEventSystem != null)
                    EventSystem.current = previousEventSystem;
            }
        }

        [Test]
        public void Wave1_DamagePopup_SpawnsOutlinedCritAndPlayerDamageWithoutErrors()
        {
            DamagePopup.ClearPoolForTests();
            try
            {
                DamagePopup.Spawn(new Vector3(0f, 1f, 0f), 42, 1, critical: false);
                DamagePopup.Spawn(new Vector3(0f, 1.5f, 0f), 99, -1, critical: true);

                // Also exercise player-damage popup entrypoint if available (e.g. after W1-T02 merges).
                bool spawnedPlayerDamage = false;
                MethodInfo playerDmg3 = typeof(DamagePopup).GetMethod(
                    "SpawnPlayerDamage",
                    BindingFlags.Public | BindingFlags.Static,
                    binder: null,
                    types: new[] { typeof(Vector3), typeof(int), typeof(int) },
                    modifiers: null);
                MethodInfo playerDmg2 = playerDmg3 == null
                    ? typeof(DamagePopup).GetMethod(
                        "SpawnPlayerDamage",
                        BindingFlags.Public | BindingFlags.Static,
                        binder: null,
                        types: new[] { typeof(Vector3), typeof(int) },
                        modifiers: null)
                    : null;
                MethodInfo spawn5 = (playerDmg3 == null && playerDmg2 == null)
                    ? typeof(DamagePopup).GetMethod(
                        "Spawn",
                        BindingFlags.Public | BindingFlags.Static,
                        binder: null,
                        types: new[] { typeof(Vector3), typeof(int), typeof(int), typeof(bool), typeof(bool) },
                        modifiers: null)
                    : null;

                if (playerDmg3 != null)
                {
                    playerDmg3.Invoke(null, new object[] { new Vector3(0f, 2f, 0f), 18, 1 });
                    spawnedPlayerDamage = true;
                }
                else if (playerDmg2 != null)
                {
                    playerDmg2.Invoke(null, new object[] { new Vector3(0f, 2f, 0f), 18 });
                    spawnedPlayerDamage = true;
                }
                else if (spawn5 != null)
                {
                    spawn5.Invoke(null, new object[] { new Vector3(0f, 2f, 0f), 18, 1, false, true });
                    spawnedPlayerDamage = true;
                }

                DamagePopup[] activePopups = Object.FindObjectsByType<DamagePopup>(FindObjectsInactive.Exclude);
                int expectedMinCount = spawnedPlayerDamage ? 3 : 2;
                Assert.GreaterOrEqual(activePopups.Length, expectedMinCount,
                    "Expected normal, critical (and player-damage when present) DamagePopup instances to spawn cleanly.");

                Font bannedLegacy = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                bool sawNormal = false;
                bool sawCrit = false;

                for (int i = 0; i < activePopups.Length; i++)
                {
                    DamagePopup popup = activePopups[i];
                    Assert.IsNotNull(popup);
                    TextMesh primary = popup.GetComponent<TextMesh>();
                    Assert.IsNotNull(primary, "DamagePopup must carry a primary TextMesh.");
                    Assert.IsFalse(string.IsNullOrEmpty(primary.text));
                    Assert.IsNotNull(primary.font, "DamagePopup must load a valid non-null font.");
                    Assert.AreNotSame(bannedLegacy, primary.font, "DamagePopup must not use banned LegacyRuntime.ttf.");

                    if (primary.text.Contains("42"))
                        sawNormal = true;
                    if (primary.text.Contains("99!"))
                        sawCrit = true;

                    // If outline/shadow child TextMeshes exist, ensure they mirror primary text and font cleanly.
                    TextMesh[] meshes = popup.GetComponentsInChildren<TextMesh>(true);
                    for (int m = 0; m < meshes.Length; m++)
                    {
                        if (meshes[m] == primary)
                            continue;
                        Assert.AreEqual(primary.text, meshes[m].text, "Outline/shadow TextMesh must mirror primary popup text.");
                        Assert.AreNotSame(bannedLegacy, meshes[m].font);
                    }
                }

                Assert.IsTrue(sawNormal, "Normal damage popup ('42') was not found.");
                Assert.IsTrue(sawCrit, "Critical damage popup ('99!') was not found.");
            }
            finally
            {
                DamagePopup[] leftovers = Object.FindObjectsByType<DamagePopup>(FindObjectsInactive.Include);
                for (int i = 0; i < leftovers.Length; i++)
                {
                    if (leftovers[i] != null)
                        Object.DestroyImmediate(leftovers[i].gameObject);
                }
                DamagePopup.ClearPoolForTests();
            }
        }

        private static int CountNamedDescendants(Transform root, string exactName)
        {
            int count = 0;
            foreach (Transform child in root)
            {
                if (child.name == exactName)
                    count++;
                count += CountNamedDescendants(child, exactName);
            }

            return count;
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            var field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Missing private field '{fieldName}' on {target.GetType().Name}");
            field.SetValue(target, value);
        }

        private static void TrySetPrivateField(object target, string fieldName, object value)
        {
            var field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            if (field != null)
                field.SetValue(target, value);
        }

        private static void InvokePrivateMethod(object target, string methodName)
        {
            var method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(method, $"Missing private method '{methodName}' on {target.GetType().Name}");
            method.Invoke(target, null);
        }
    }
}
