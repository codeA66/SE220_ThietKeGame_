using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.Player.StateMachine;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DeadCells.NhaGiamGiengChuong.Tests.Unit
{
    public sealed class VaultAChamberTests
    {
        private const string PlayerPrefabPath = "Assets/_Project/Features/Player/Prefabs/Player.prefab";
        private const string InputActionsPath = "Assets/_Project/Settings/Input/InputSystem_Actions.inputactions";
        private string _previousScene;
        private readonly List<GameObject> _created = new();
        private readonly InputTestFixture _inputFixture = new();
        private bool _inputFixtureActive;

        private sealed class DummyPlayState : IPlayerState
        {
            public void Enter() { }
            public void Exit() { }
            public void Tick() { }
            public void FixedTick() { }
        }

        [SetUp]
        public void SetUp()
        {
            _previousScene = Assets.GeometryAuditHelper.CaptureCurrentScenePath();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _inputFixture.Setup();
            _inputFixtureActive = true;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                {
                    var hub = _created[i].GetComponent<CombatAudioHub>();
                    if (hub != null)
                        typeof(CombatAudioHub).GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(hub, null);
                    Object.DestroyImmediate(_created[i]);
                }
            }
            _created.Clear();
            Time.timeScale = 1f;
            MinimapHud.SetSequenceBlocked(false);
            if (_inputFixtureActive)
            {
                _inputFixture.TearDown();
                _inputFixtureActive = false;
            }
            Assets.GeometryAuditHelper.RestoreScene(_previousScene);
        }

        private GameObject Track(GameObject go)
        {
            _created.Add(go);
            return go;
        }

        private void CreateCoreFixture(
            out LevelRunController run,
            out PlayerController player,
            out Health playerHealth,
            out BoxCollider2D playerCol,
            out CameraFollow2D camFollow,
            out ScreenFadeOverlay fader,
            out InputActionAsset actions)
        {
            actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);

            var hubGo = Track(new GameObject("AudioHub"));
            var hub = hubGo.AddComponent<CombatAudioHub>();
            typeof(CombatAudioHub).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(hub, null);

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            var playerGo = Track((GameObject)PrefabUtility.InstantiatePrefab(prefab));
            playerGo.transform.position = new Vector3(1.0f, 0f, 0f);
            player = playerGo.GetComponent<PlayerController>();
            playerHealth = playerGo.GetComponent<Health>();
            playerCol = playerGo.GetComponent<BoxCollider2D>();
            var input = playerGo.GetComponent<PlayerInputReader>();
            var hitStop = Track(new GameObject("HitStop")).AddComponent<HitStop>();

            typeof(Health).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(playerHealth, null);
            typeof(PlayerInputReader).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(input, null);
            typeof(PlayerController).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(player, null);
            typeof(PlayerController).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(player, null);
            var machine = (PlayerStateMachine)typeof(PlayerController).GetField("_machine", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(player);
            machine.ForceChangeState(machine.Idle);

            run = Track(new GameObject("Run")).AddComponent<LevelRunController>();
            run.Configure(player, playerHealth, input, null, hitStop);
            Assert.IsTrue(run.TickIntro(new DummyPlayState(), 0f));

            var camGo = Track(new GameObject("Cam"));
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 7f;
            cam.aspect = 16f / 9f;
            camFollow = camGo.AddComponent<CameraFollow2D>();
            var soCam = new SerializedObject(camFollow);
            soCam.FindProperty("_target").objectReferenceValue = playerGo.transform;
            soCam.FindProperty("_useBounds").boolValue = true;
            soCam.FindProperty("_bounds").rectValue = new Rect(-104f, -20f, 340f, 86f);
            soCam.ApplyModifiedPropertiesWithoutUndo();
            typeof(CameraFollow2D).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(camFollow, null);

            var faderGo = Track(new GameObject("Fader"));
            var cg = faderGo.AddComponent<CanvasGroup>();
            var topBar = Track(new GameObject("TopBar", typeof(RectTransform))).GetComponent<RectTransform>();
            var botBar = Track(new GameObject("BotBar", typeof(RectTransform))).GetComponent<RectTransform>();
            fader = faderGo.AddComponent<ScreenFadeOverlay>();
            fader.Configure(cg, topBar, botBar, 96f);
        }

        [Test]
        public void CrackedMasonry_BreaksOnHealthDeath_SwapsVisualsDisablesHurtboxAndUnlocksEntry()
        {
            CreateCoreFixture(out var run, out var player, out var pHealth, out var pCol, out var cam, out var fader, out var actions);

            var entryGo = Track(new GameObject("Entry"));
            var entryTrigger = entryGo.AddComponent<BoxCollider2D>();
            entryTrigger.isTrigger = true;
            var entry = entryGo.AddComponent<PassageTransition>();
            entry.Configure(run, player, pHealth, pCol, entryTrigger, actions, null, fader, cam,
                new Vector2(180f, 29f), 1, new Rect(176f, 27f, 28f, 24f), true, null, null, null, 0.55f, null, startsUnlocked: false);

            var wallGo = Track(new GameObject("I22_WallA_Masonry"));
            var wallHealth = wallGo.AddComponent<Health>();
            wallHealth.Initialize(1, 0f);
            var hurtboxCol = wallGo.AddComponent<BoxCollider2D>();
            hurtboxCol.isTrigger = true;
            var intactVis = Track(new GameObject("Intact"));
            var fissureVis = Track(new GameObject("Fissure"));
            fissureVis.SetActive(false);

            var masonry = wallGo.AddComponent<CrackedMasonry>();
            masonry.Configure(wallHealth, hurtboxCol, intactVis, fissureVis, entry, null);

            Assert.IsFalse(masonry.IsBroken);
            Assert.IsFalse(entry.IsUnlocked);
            Assert.IsTrue(intactVis.activeSelf);
            Assert.IsFalse(fissureVis.activeSelf);

            Assert.IsTrue(wallHealth.TakeDamage(new DamageInfo(10, -1, 0f, 0f, false, player.gameObject)));
            Assert.IsTrue(masonry.IsBroken);
            Assert.IsTrue(entry.IsUnlocked);
            Assert.IsFalse(intactVis.activeSelf);
            Assert.IsTrue(fissureVis.activeSelf);
            Assert.IsFalse(hurtboxCol.enabled);

            // Second hit is a no-op
            Assert.IsFalse(wallHealth.TakeDamage(new DamageInfo(10, -1, 0f, 0f, false, player.gameObject)));
        }

        [Test]
        public void PassageTransition_RejectsLockedAndReentrantPresses_TogglesRoomAndParallax_AndSwapsBounds()
        {
            CreateCoreFixture(out var run, out var player, out var pHealth, out var pCol, out var cam, out var fader, out var actions);
            player.TeleportTo(new Vector2(0.8f, 0f), -1);
            Physics2D.SyncTransforms();

            var roomRoot = Track(new GameObject("Room_VaultA"));
            roomRoot.SetActive(false);
            var parallaxRoot = Track(new GameObject("Prison_Parallax_R5"));
            parallaxRoot.SetActive(true);

            var entryGo = Track(new GameObject("I22_VaultA_Entry"));
            entryGo.transform.position = new Vector3(0.8f, 0f, 0f);
            var trig = entryGo.AddComponent<BoxCollider2D>();
            trig.isTrigger = true;
            trig.size = new Vector2(2f, 2.5f);
            Physics2D.SyncTransforms();

            var entry = entryGo.AddComponent<PassageTransition>();
            var vaultBounds = new Rect(176f, 27f, 28f, 24f);
            entry.Configure(run, player, pHealth, pCol, trig, actions, null, fader, cam,
                new Vector2(180f, 29f), 1, vaultBounds, true, roomRoot, parallaxRoot, null, 0.55f, null, startsUnlocked: false);

            // Locked rejects transition
            Assert.IsFalse(entry.TryBeginTransition());

            entry.Unlock();
            fader.SetTransitioning(true);
            Assert.IsFalse(entry.TryBeginTransition(), "Must reject re-entrant press while ScreenFadeOverlay.IsTransitioning.");
            fader.SetTransitioning(false);

            // Execute routine deterministically with zero fade duration
            var so = new SerializedObject(entry);
            so.FindProperty("_fadeDuration").floatValue = 0f;
            so.ApplyModifiedPropertiesWithoutUndo();

            IEnumerator routine = entry.ExecuteTransitionRoutine();
            int safety = 0;
            while (routine.MoveNext() && safety++ < 64) { }

            Assert.IsTrue(roomRoot.activeSelf, "Entering VaultA must activate Room_VaultA.");
            Assert.IsFalse(parallaxRoot.activeSelf, "Entering VaultA must hide Prison_Parallax_R5.");
            Assert.AreEqual(vaultBounds, cam.CurrentBounds);
            Assert.AreEqual(180f, player.transform.position.x, 0.05f);
            Assert.AreEqual(29f, player.transform.position.y, 0.05f);
            Assert.IsFalse(player.IsInScriptedSequence, "Player must regain free control after fade-in.");
        }

        [Test]
        public void ChamberFramingSequence_PlaysOnceOnly_UnlocksInscription_AndCleansUpOnDisable()
        {
            CreateCoreFixture(out var run, out var player, out var pHealth, out var pCol, out var cam, out var fader, out var actions);
            var floor = Track(new GameObject("Floor_VaultA"));
            floor.layer = Assets.GeometryAuditHelper.LayerGround;
            var floorCol = floor.AddComponent<BoxCollider2D>();
            floorCol.offset = new Vector2(190f, 28.5f);
            floorCol.size = new Vector2(30f, 1f);

            player.TeleportTo(new Vector2(183.5f, 29f), 1);
            Physics2D.SyncTransforms();

            var hudGo = Track(new GameObject("GameplayHUD"));
            var hudCanvas = hudGo.AddComponent<Canvas>();
            hudCanvas.enabled = true;
            var statsStrip = Track(new GameObject("StatsStrip"));
            statsStrip.SetActive(true);

            var insGo = Track(new GameObject("I24_VaultA_Inscription"));
            var insTrig = insGo.AddComponent<BoxCollider2D>();
            insTrig.isTrigger = true;
            var insPrompt = Track(new GameObject("Prompt"));
            var insBanner = Track(new GameObject("Banner"));
            var insText = insBanner.AddComponent<Text>();
            var inscription = insGo.AddComponent<WallInscription>();
            inscription.Configure("Bức Họa Không Đề Tên", "Quote Body", run, player, pHealth, pCol, insTrig, actions, insPrompt, insBanner, insText, startsUnlocked: false);

            var seqGo = Track(new GameObject("VaultA_FramingSequence"));
            seqGo.transform.position = new Vector3(183.5f, 29f, 0f);
            var seqTrig = seqGo.AddComponent<BoxCollider2D>();
            seqTrig.isTrigger = true;
            seqTrig.size = new Vector2(1.5f, 18f);
            var audioSrc = seqGo.AddComponent<AudioSource>();
            var seq = seqGo.AddComponent<ChamberFramingSequence>();
            seq.Configure(run, player, pHealth, pCol, seqTrig, cam, fader, audioSrc, 0.55f, hudCanvas, statsStrip, inscription,
                walkTargetX: 190.0f, walkSpeedMultiplier: 0.38f, cameraFocusPoint: new Vector2(191.5f, 37.2f),
                focusSmoothTime: 1.5f, focusOrthoSize: 5.2f, holdDuration: 0f, returnSmoothTime: 0f);

            Assert.IsFalse(inscription.IsUnlocked);
            Assert.IsFalse(seq.HasPlayed);

            // Step sequence until player arrives (simulate walk completion)
            IEnumerator routine = seq.ExecuteSequenceRoutine();
            Assert.IsTrue(routine.MoveNext());
            Assert.IsTrue(seq.HasPlayed);
            Assert.IsTrue(seq.IsPlaying);
            Assert.IsTrue(player.IsInScriptedSequence);
            Assert.IsFalse(hudCanvas.enabled);

            // Second trigger must be rejected (one-shot guard)
            Assert.IsFalse(seq.TryTrigger());

            // Interrupt cleanup via OnDisable restores HUD, letterbox, camera focus, and player control
            typeof(ChamberFramingSequence).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(seq, null);
            Assert.IsFalse(seq.IsPlaying);
            Assert.IsTrue(hudCanvas.enabled);
            Assert.AreEqual(0f, fader.LetterboxAmount, 0.001f);
            Assert.IsFalse(cam.IsFocusOverrideActive);
            Assert.AreEqual(7f, cam.GetComponent<Camera>().orthographicSize, 0.001f);
            Assert.IsFalse(player.IsInScriptedSequence);
        }

        [Test]
        public void PassageTransition_SubscribesToStarted_AndRestoresParallaxAndAmbientOnMidEntryDisableOrRunEnd()
        {
            CreateCoreFixture(out var run, out var player, out var pHealth, out var pCol, out var cam, out var fader, out var actions);
            player.TeleportTo(new Vector2(0.8f, 0f), -1);
            Physics2D.SyncTransforms();

            var roomRoot = Track(new GameObject("Room_VaultA"));
            roomRoot.SetActive(false);
            var parallaxRoot = Track(new GameObject("Prison_Parallax_R5"));
            parallaxRoot.SetActive(true);

            var entryGo = Track(new GameObject("I22_VaultA_Entry"));
            entryGo.transform.position = new Vector3(0.8f, 0f, 0f);
            var trig = entryGo.AddComponent<BoxCollider2D>();
            trig.isTrigger = true;
            trig.size = new Vector2(2f, 2.5f);
            Physics2D.SyncTransforms();

            var entry = entryGo.AddComponent<PassageTransition>();
            entry.Configure(run, player, pHealth, pCol, trig, actions, null, fader, cam,
                new Vector2(180f, 29f), 1, new Rect(176f, 27f, 28f, 24f), true, roomRoot, parallaxRoot, null, 0.55f, null, startsUnlocked: true);

            var soEntry = new SerializedObject(entry);
            soEntry.FindProperty("_fadeDuration").floatValue = 0f;
            soEntry.ApplyModifiedPropertiesWithoutUndo();

            // Run real entry transition (sets chamber occupied, hides parallax, ducks ambient), then disable
            IEnumerator enterRoutine = entry.ExecuteTransitionRoutine();
            int guard = 0;
            while (enterRoutine.MoveNext() && guard++ < 64) { }
            Assert.IsFalse(parallaxRoot.activeSelf);
            Assert.AreEqual(0f, CombatAudioHub.AmbientMultiplier, 0.001f);

            typeof(PassageTransition).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(entry, null);

            Assert.IsTrue(parallaxRoot.activeSelf, "Post-entry disable must restore Prison_Parallax_R5.");
            Assert.AreEqual(1f, CombatAudioHub.AmbientMultiplier, 0.001f, "Disable while inside VaultA must restore ambient multiplier to 1f.");
        }

        [Test]
        public void WallInscription_UsesInteractStartedForHoldAction_AndRunEndSuppressesHudRestoreInSequence()
        {
            CreateCoreFixture(out var run, out var player, out var pHealth, out var pCol, out var cam, out var fader, out var actions);
            var hudGo = Track(new GameObject("GameplayHUD"));
            var hudCanvas = hudGo.AddComponent<Canvas>();
            hudCanvas.enabled = true;

            // Verify WallInscription opens immediately on Interact.started without waiting for Hold completion.
            var actionsClone = Object.Instantiate(actions);
            var interactAction = actionsClone.FindActionMap("Player", throwIfNotFound: true)
                .FindAction("Interact", throwIfNotFound: true);
            StringAssert.Contains("Hold", interactAction.interactions,
                "Player/Interact must retain Hold interaction so started-vs-performed is exercised.");

            int performedCount = 0;
            void OnPerformed(InputAction.CallbackContext _) => performedCount++;
            interactAction.performed += OnPerformed;

            player.TeleportTo(new Vector2(191.5f, 29f), 1);
            var insGo = Track(new GameObject("I24_VaultA_Inscription"));
            insGo.transform.position = new Vector3(191.5f, 29f, 0f);
            var insTrig = insGo.AddComponent<BoxCollider2D>();
            insTrig.isTrigger = true;
            insTrig.offset = new Vector2(0f, 1f);
            insTrig.size = new Vector2(3.5f, 2.5f);
            Physics2D.SyncTransforms();

            var prompt = Track(new GameObject("Prompt"));
            var banner = Track(new GameObject("Banner"));
            var bannerText = banner.AddComponent<Text>();
            var inscription = insGo.AddComponent<WallInscription>();
            inscription.Configure("Bức Họa Không Đề Tên", "Test Quote", run, player, pHealth, pCol, insTrig, actionsClone, prompt, banner, bannerText, startsUnlocked: true);

            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                interactAction.Enable();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
                InputSystem.Update();

                Assert.AreEqual(InputActionPhase.Started, interactAction.phase,
                    "Pressing E once on Hold Interact must enter Started without waiting for hold completion.");
                Assert.AreEqual(0, performedCount,
                    "Hold Interact must not have completed performed phase on initial press.");
                Assert.IsTrue(inscription.IsReading,
                    "WallInscription must open quote immediately via Interact.started.");
                Assert.IsTrue(banner.activeSelf);

                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
                Assert.IsTrue(inscription.IsReading,
                    "Releasing E before hold completion must leave quote open.");
                Assert.AreEqual(0, performedCount);
            }
            finally
            {
                interactAction.performed -= OnPerformed;
                interactAction.Disable();
                if (insGo != null)
                    insGo.SetActive(false);
                if (keyboard != null && keyboard.added)
                    InputSystem.RemoveDevice(keyboard);
                Object.DestroyImmediate(actionsClone);
            }

            var seqGo = Track(new GameObject("Seq_RunEnd"));
            var seqTrig = seqGo.AddComponent<BoxCollider2D>();
            seqTrig.isTrigger = true;
            var audioSrc = seqGo.AddComponent<AudioSource>();
            var seq = seqGo.AddComponent<ChamberFramingSequence>();
            seq.Configure(run, player, pHealth, pCol, seqTrig, cam, fader, audioSrc, 0.55f, hudCanvas, null, null);

            // Start sequence, then end run via death -> sequence aborts and does NOT re-enable gameplay HUD over ResultPanel
            IEnumerator routine = seq.ExecuteSequenceRoutine();
            Assert.IsTrue(routine.MoveNext());
            Assert.IsFalse(hudCanvas.enabled);

            int frame = Time.frameCount;
            run.RequestLoss(frame);
            run.ResolvePendingOutcome(frame + 1);
            Assert.AreEqual(LevelPhase.Ended, run.Phase);

            Assert.IsFalse(seq.IsPlaying, "Sequence must abort immediately when run ends.");
            Assert.IsFalse(hudCanvas.enabled, "Run end must not restore gameplay HUD over ResultPanel.");
            Assert.IsFalse(cam.IsFocusOverrideActive);
            Assert.AreEqual(0f, fader.LetterboxAmount, 0.001f);
            Assert.IsFalse(player.IsInScriptedSequence);
        }

        [Test]
        public void WallInscription_StaysHiddenWhileLocked_TogglesQuoteWhenUnlocked_AndAutoClosesOutOfRange()
        {
            CreateCoreFixture(out var run, out var player, out var pHealth, out var pCol, out _, out _, out var actions);
            player.TeleportTo(new Vector2(191.5f, 29f), 1);

            var insGo = Track(new GameObject("I24_VaultA_Inscription"));
            insGo.transform.position = new Vector3(191.5f, 29f, 0f);
            var insTrig = insGo.AddComponent<BoxCollider2D>();
            insTrig.isTrigger = true;
            insTrig.offset = new Vector2(0f, 1f);
            insTrig.size = new Vector2(3.5f, 2.5f);
            Physics2D.SyncTransforms();

            var prompt = Track(new GameObject("Prompt"));
            var banner = Track(new GameObject("Banner"));
            var text = banner.AddComponent<Text>();
            var inscription = insGo.AddComponent<WallInscription>();
            inscription.Configure("Bức Họa Không Đề Tên", "Test Quote", run, player, pHealth, pCol, insTrig, actions, prompt, banner, text, startsUnlocked: false);

            inscription.RefreshState();
            Assert.IsFalse(inscription.PromptVisible);
            Assert.IsFalse(inscription.TryToggleReading());
            Assert.IsFalse(banner.activeSelf);

            inscription.Unlock();
            inscription.RefreshState();
            Assert.IsTrue(inscription.PromptVisible);
            Assert.IsTrue(inscription.TryToggleReading());
            Assert.IsTrue(inscription.IsReading);
            Assert.IsTrue(banner.activeSelf);
            StringAssert.Contains("Test Quote", text.text);

            // Walking away auto-closes banner
            player.TeleportTo(new Vector2(180f, 29f), -1);
            Physics2D.SyncTransforms();
            inscription.RefreshState();
            Assert.IsFalse(inscription.IsReading);
            Assert.IsFalse(banner.activeSelf);
        }

        [Test]
        public void VaultASpriteImporters_Enforce24PpuPointForAll13Props_AndPreserveWallTapestry04()
        {
            const string spriteFolder = "Assets/_Project/Art/Environment/Prison/Sprites";
            string[] pixelSprites =
            {
                "VaultA_CathedralBackdrop.png",
                "VaultA_SunArchWindow.png",
                "VaultA_SunbeamShaft.png",
                "VaultA_SandstoneColumn.png",
                "VaultA_RoyalBanner.png",
                "VaultA_Candelabra.png",
                "VaultA_AltarDais.png",
                "VaultA_HangingIvy.png",
                "VaultA_StonePlinth.png",
                "VaultA_RoyalCarpet.png",
                "VaultA_MossFlowers.png",
                "VaultA_CrackedWallPatch.png",
                "VaultA_DarkFissure.png",
            };

            foreach (string fileName in pixelSprites)
            {
                string path = $"{spriteFolder}/{fileName}";
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                Assert.IsNotNull(importer, $"Missing TextureImporter for {path}");
                Assert.AreEqual(TextureImporterType.Sprite, importer.textureType, $"[{fileName}] must import as Sprite.");
                Assert.AreEqual(SpriteImportMode.Single, importer.spriteImportMode, $"[{fileName}] must use Single sprite mode.");
                Assert.AreEqual(24f, importer.spritePixelsPerUnit, 0.01f, $"[{fileName}] must import at 24 PPU to match Prison tiles 1:1.");
                Assert.AreEqual(FilterMode.Point, importer.filterMode, $"[{fileName}] must use FilterMode.Point (zero Bilinear blur).");
                Assert.AreEqual(TextureImporterCompression.Uncompressed, importer.textureCompression, $"[{fileName}] must remain Uncompressed.");
                Assert.IsFalse(importer.mipmapEnabled, $"[{fileName}] must disable mipmaps.");
            }

            var tapestryImporter = AssetImporter.GetAtPath($"{spriteFolder}/WallTapestry_04.png") as TextureImporter;
            Assert.IsNotNull(tapestryImporter, "Missing TextureImporter for WallTapestry_04.png");
            Assert.AreEqual(135f, tapestryImporter.spritePixelsPerUnit, 0.01f, "WallTapestry_04 must stay at 135 PPU.");
            Assert.AreEqual(FilterMode.Bilinear, tapestryImporter.filterMode, "WallTapestry_04 must preserve Bilinear centerpiece filtering.");
            Assert.AreEqual(2048, tapestryImporter.maxTextureSize, "WallTapestry_04 must preserve 2048 max texture size.");

            var vaultPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Features/NhaGiamGiengChuong/Rooms/VaultA.prefab");
            Assert.IsNotNull(vaultPrefab, "Missing VaultA.prefab.");
            foreach (var sr in vaultPrefab.GetComponentsInChildren<SpriteRenderer>(true))
            {
                Vector3 scale = sr.transform.localScale;
                Assert.AreEqual(1f, Mathf.Abs(scale.x), 0.001f, $"VaultA sprite '{sr.name}' must use 1:1 pixel scale X (got {scale.x:F3}).");
                Assert.AreEqual(1f, scale.y, 0.001f, $"VaultA sprite '{sr.name}' must use 1:1 pixel scale Y (got {scale.y:F3}).");
            }
        }

        [Test]
        public void VaultAUiPolish_UsesCuratedFontsZeroBannedFonts_AndInscriptionBannerClearsTapestryBottom()
        {
            string builderVaultAPath = Path.Combine(
                Application.dataPath,
                "_Project", "Features", "NhaGiamGiengChuong", "Editor", "NhaGiamGiengChuongBuilder.VaultA.cs");
            Assert.IsTrue(File.Exists(builderVaultAPath), $"Missing builder file at {builderVaultAPath}");
            string source = File.ReadAllText(builderVaultAPath);
            string bannedBuiltinFont = string.Concat("Legacy", "Runtime.ttf");
            Assert.IsFalse(source.Contains(bannedBuiltinFont, StringComparison.Ordinal),
                "NhaGiamGiengChuongBuilder.VaultA.cs must not reference Unity's banned built-in font.");
            StringAssert.Contains("crimson_pro_bold.ttf", source);
            StringAssert.Contains("crimson_pro_regular.ttf", source);
            StringAssert.Contains("jetbrains_mono_regular.ttf", source);

            EditorSceneManager.OpenScene(Assets.GeometryAuditHelper.ScenePath, OpenSceneMode.Single);

            var passages = Object.FindObjectsByType<PassageTransition>(FindObjectsInactive.Include);
            var entry = passages.Single(p => p.name == "I22_VaultA_Entry");
            var exit = passages.Single(p => p.name == "I23_VaultA_Exit");
            var inscription = Object.FindAnyObjectByType<WallInscription>(FindObjectsInactive.Include);
            var fader = Object.FindAnyObjectByType<ScreenFadeOverlay>(FindObjectsInactive.Include);
            Assert.IsNotNull(inscription, "Missing WallInscription in scene.");
            Assert.IsNotNull(fader, "Missing ScreenFadeOverlay in scene.");

            string[] allowedCuratedFontNames = { "crimson_pro_bold", "crimson_pro_regular", "jetbrains_mono_regular" };
            void AssertCuratedTexts(GameObject uiRoot, string label)
            {
                Assert.IsNotNull(uiRoot, $"Missing UI root for {label}");
                var texts = uiRoot.GetComponentsInChildren<Text>(true);
                Assert.IsNotEmpty(texts, $"Expected at least one Text under {label}");
                foreach (var txt in texts)
                {
                    Assert.IsNotNull(txt.font, $"[{label}/{txt.name}] Text.font must not be null.");
                    string fontName = txt.font.name;
                    Assert.IsTrue(
                        allowedCuratedFontNames.Any(allowed => string.Equals(fontName, allowed, StringComparison.OrdinalIgnoreCase)),
                        $"[{label}/{txt.name}] uses non-curated font '{fontName}'. Expected Crimson Pro or JetBrains Mono.");
                }
            }

            AssertCuratedTexts(entry.PromptIndicator, "I22_VaultA_Entry.Prompt");
            AssertCuratedTexts(exit.PromptIndicator, "I23_VaultA_Exit.Prompt");
            AssertCuratedTexts(inscription.PromptIndicator, "I24_VaultA_Inscription.Prompt");
            AssertCuratedTexts(inscription.BannerRoot, "I24_VaultA_Inscription.Banner");

            Assert.IsNotNull(inscription.TitleText, "WallInscription must wire a dedicated TitleText.");
            Assert.IsNotNull(inscription.BannerText, "WallInscription must wire a dedicated body BannerText.");
            Assert.AreNotSame(inscription.TitleText, inscription.BannerText, "TitleText and BannerText must be distinct Text elements.");
            Assert.GreaterOrEqual(inscription.BannerText.lineSpacing, 1.24f,
                "Inscription body Text must keep lineSpacing >= 1.24f for stacked Vietnamese diacritics.");
            Assert.IsNotNull(inscription.BannerRoot.transform.Find("DismissHint"), "InscriptionBanner must include DismissHint.");
            Assert.IsNotNull(inscription.BannerRoot.transform.Find("DividerRule"), "InscriptionBanner must include DividerRule.");

            var roomsRoot = GameObject.Find("Rooms");
            var vaultTr = roomsRoot.transform.Find("Room_VaultA");
            var tapestrySr = vaultTr.GetComponentsInChildren<SpriteRenderer>(true)
                .Single(sr => sr.sprite != null && sr.sprite.name == "WallTapestry_04");
            float tapestryBottomY = tapestrySr.transform.position.y - tapestrySr.sprite.bounds.size.y * 0.5f;

            var bannerRect = inscription.BannerRoot.GetComponent<RectTransform>();
            float bannerHalfHeightWorld = bannerRect.sizeDelta.y * bannerRect.lossyScale.y * 0.5f;
            float bannerTopY = inscription.BannerRoot.transform.position.y + bannerHalfHeightWorld;
            Assert.Less(bannerTopY, tapestryBottomY - 0.10f,
                $"InscriptionBanner top ({bannerTopY:F3}) must sit strictly below WallTapestry_04 bottom ({tapestryBottomY:F3}) with zero occlusion.");

            var promptRect = inscription.PromptIndicator.GetComponent<RectTransform>();
            float promptTopY = inscription.PromptIndicator.transform.position.y + promptRect.sizeDelta.y * promptRect.lossyScale.y * 0.5f;
            Assert.Less(promptTopY, tapestryBottomY,
                $"Inscription PromptIndicator top ({promptTopY:F3}) must sit below WallTapestry_04 bottom ({tapestryBottomY:F3}).");

            var scaler = fader.GetComponent<CanvasScaler>();
            Assert.IsNotNull(scaler, "VaultA_ScreenFadeOverlay must have a CanvasScaler.");
            Assert.AreEqual(0.5f, scaler.matchWidthOrHeight, 0.001f,
                "VaultA_ScreenFadeOverlay CanvasScaler must balance width/height scaling (0.5f).");
            Assert.IsNotNull(fader.transform.Find("LetterboxTop/GoldHairline"), "LetterboxTop must include GoldHairline accent.");
            Assert.IsNotNull(fader.transform.Find("LetterboxBottom/GoldHairline"), "LetterboxBottom must include GoldHairline accent.");
        }

        [Test]
        public void WallInscription_SupportsSplitTitleAndBody_AndBlocksInteractWhenPaused()
        {
            CreateCoreFixture(out var run, out var player, out var pHealth, out var pCol, out _, out _, out var actions);
            player.TeleportTo(new Vector2(190.0f, 29f), 1);

            var insGo = Track(new GameObject("I24_VaultA_Inscription"));
            insGo.transform.position = new Vector3(190.0f, 29f, 0f);
            var insTrig = insGo.AddComponent<BoxCollider2D>();
            insTrig.isTrigger = true;
            insTrig.offset = new Vector2(0f, 1.2f);
            insTrig.size = new Vector2(3.5f, 2.4f);
            Physics2D.SyncTransforms();

            var prompt = Track(new GameObject("Prompt", typeof(RectTransform), typeof(CanvasGroup)));
            var banner = Track(new GameObject("Banner", typeof(RectTransform), typeof(CanvasGroup)));
            var titleGo = Track(new GameObject("TitleText", typeof(RectTransform)));
            titleGo.transform.SetParent(banner.transform, false);
            var titleText = titleGo.AddComponent<Text>();
            var bodyGo = Track(new GameObject("LoreText", typeof(RectTransform)));
            bodyGo.transform.SetParent(banner.transform, false);
            var bodyText = bodyGo.AddComponent<Text>();

            var inscription = insGo.AddComponent<WallInscription>();
            inscription.Configure(
                "Bức Họa Không Đề Tên",
                "Khoảng nắng chẳng bao giờ tắt.",
                run,
                player,
                pHealth,
                pCol,
                insTrig,
                actions,
                prompt,
                banner,
                bodyText,
                startsUnlocked: true,
                titleText: titleText);

            Assert.AreEqual("Bức Họa Không Đề Tên", titleText.text);
            Assert.AreEqual("Khoảng nắng chẳng bao giờ tắt.", bodyText.text,
                "Split title/body mode must keep body text clean without duplicating the title.");
            Assert.IsTrue(inscription.PromptVisible);
            Assert.IsTrue(inscription.TryToggleReading());
            Assert.IsTrue(inscription.IsReading);
            Assert.IsTrue(banner.activeSelf);

            // Pausing the game blocks interaction and auto-closes open banner
            Time.timeScale = 0f;
            inscription.RefreshState();
            Assert.IsFalse(inscription.IsReading, "Pausing (Time.timeScale == 0) must close open inscription banner.");
            Assert.IsFalse(inscription.PromptVisible, "Pausing must hide inscription prompt.");
            Assert.IsFalse(inscription.TryToggleReading(), "Pausing must block TryToggleReading.");

            Time.timeScale = 1f;
            inscription.RefreshState();
            Assert.IsTrue(inscription.PromptVisible, "Unpausing must restore inscription prompt.");
            Assert.IsTrue(inscription.TryToggleReading(), "Unpausing must allow TryToggleReading again.");
        }

        [Test]
        public void PassageTransition_BlocksInteractWhenPaused()
        {
            CreateCoreFixture(out var run, out var player, out var pHealth, out var pCol, out var cam, out var fader, out var actions);
            player.TeleportTo(new Vector2(0.8f, 0f), -1);
            Physics2D.SyncTransforms();

            var entryGo = Track(new GameObject("I22_VaultA_Entry"));
            entryGo.transform.position = new Vector3(0.8f, 0f, 0f);
            var trig = entryGo.AddComponent<BoxCollider2D>();
            trig.isTrigger = true;
            trig.size = new Vector2(2f, 2.5f);
            Physics2D.SyncTransforms();

            var prompt = Track(new GameObject("Prompt", typeof(RectTransform), typeof(CanvasGroup)));
            var entry = entryGo.AddComponent<PassageTransition>();
            entry.Configure(run, player, pHealth, pCol, trig, actions, prompt, fader, cam,
                new Vector2(180f, 29f), 1, new Rect(176f, 27f, 28f, 24f), true, null, null, null, 0.55f, null, startsUnlocked: true);

            Assert.IsTrue(entry.PromptVisible);

            Time.timeScale = 0f;
            typeof(PassageTransition).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(entry, null);
            Assert.IsFalse(entry.PromptVisible, "Pausing must hide passage prompt.");
            Assert.IsFalse(entry.TryBeginTransition(), "Pausing must reject PassageTransition interaction.");

            Time.timeScale = 1f;
            typeof(PassageTransition).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(entry, null);
            Assert.IsTrue(entry.PromptVisible, "Unpausing must restore passage prompt.");
        }

        [Test]
        public void ChamberFramingSequence_TogglesMinimapSequenceBlocked_AcrossCompletionDisableAndRunEnd()
        {
            CreateCoreFixture(out var run, out var player, out var pHealth, out var pCol, out var cam, out var fader, out var actions);
            var floor = Track(new GameObject("Floor_VaultA"));
            floor.layer = Assets.GeometryAuditHelper.LayerGround;
            var floorCol = floor.AddComponent<BoxCollider2D>();
            floorCol.offset = new Vector2(190f, 28.5f);
            floorCol.size = new Vector2(30f, 1f);

            var hudGo = Track(new GameObject("GameplayHUD"));
            var hudCanvas = hudGo.AddComponent<Canvas>();
            hudCanvas.enabled = true;

            // Case A: Normal completion sets and clears MinimapHud.IsSequenceBlocked cleanly
            MinimapHud.SetSequenceBlocked(false);
            player.TeleportTo(new Vector2(188.8f, 29f), 1);
            Physics2D.SyncTransforms();
            player.Context.RefreshFrame();

            var seqGoA = Track(new GameObject("Seq_Complete"));
            var seqTrigA = seqGoA.AddComponent<BoxCollider2D>();
            seqTrigA.isTrigger = true;
            var seqA = seqGoA.AddComponent<ChamberFramingSequence>();
            seqA.Configure(run, player, pHealth, pCol, seqTrigA, cam, fader, seqGoA.AddComponent<AudioSource>(), 0.55f,
                hudCanvas, null, null, walkTargetX: 188.8f, holdDuration: 0f, returnSmoothTime: 0f);

            var routineA = seqA.ExecuteSequenceRoutine();
            Assert.IsTrue(routineA.MoveNext());
            Assert.IsTrue(MinimapHud.IsSequenceBlocked, "Framing sequence must block MinimapHud while playing.");

            var machine = (PlayerStateMachine)typeof(PlayerController).GetField("_machine", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(player);
            int guard = 0;
            while (routineA.MoveNext() && guard++ < 64)
            {
                player.Context.RefreshFrame();
                machine.FixedTick();
                machine.Tick();
            }
            Assert.IsFalse(seqA.IsPlaying);
            Assert.IsFalse(MinimapHud.IsSequenceBlocked, "Normal completion must release MinimapHud.IsSequenceBlocked.");

            // Case B: OnDisable interrupt releases MinimapHud.IsSequenceBlocked
            var seqGoB = Track(new GameObject("Seq_Disable"));
            var seqB = seqGoB.AddComponent<ChamberFramingSequence>();
            seqB.Configure(run, player, pHealth, pCol, seqGoB.AddComponent<BoxCollider2D>(), cam, fader, seqGoB.AddComponent<AudioSource>(), 0.55f,
                hudCanvas, null, null, walkTargetX: 190.0f, holdDuration: 0f, returnSmoothTime: 0f);
            var routineB = seqB.ExecuteSequenceRoutine();
            Assert.IsTrue(routineB.MoveNext());
            Assert.IsTrue(MinimapHud.IsSequenceBlocked);
            typeof(ChamberFramingSequence).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(seqB, null);
            Assert.IsFalse(MinimapHud.IsSequenceBlocked, "OnDisable interrupt must release MinimapHud.IsSequenceBlocked.");

            // Case C: Run end releases MinimapHud.IsSequenceBlocked while keeping gameplay HUD hidden
            var seqGoC = Track(new GameObject("Seq_RunEndMinimap"));
            var seqC = seqGoC.AddComponent<ChamberFramingSequence>();
            seqC.Configure(run, player, pHealth, pCol, seqGoC.AddComponent<BoxCollider2D>(), cam, fader, seqGoC.AddComponent<AudioSource>(), 0.55f,
                hudCanvas, null, null, walkTargetX: 190.0f, holdDuration: 0f, returnSmoothTime: 0f);
            var routineC = seqC.ExecuteSequenceRoutine();
            Assert.IsTrue(routineC.MoveNext());
            Assert.IsTrue(MinimapHud.IsSequenceBlocked);

            int frame = Time.frameCount;
            run.RequestLoss(frame);
            run.ResolvePendingOutcome(frame + 1);
            Assert.IsFalse(MinimapHud.IsSequenceBlocked, "Run end must release MinimapHud.IsSequenceBlocked.");
            Assert.IsFalse(hudCanvas.enabled, "Run end must keep gameplay HUD hidden.");
        }

        [Test]
        public void VaultALookDevRound2_ShadersMaterialsNormalsDecalGuardAndTheatricalLightingAreWired()
        {
            // 1. Custom VaultA shaders compile cleanly
            string[] customShaders =
            {
                "DeadCells/VaultASanctuaryGodRay2D",
                "DeadCells/VaultAStainedGlass2D",
                "DeadCells/VaultACandleFlame2D",
            };
            foreach (string shaderName in customShaders)
            {
                Shader sh = Shader.Find(shaderName);
                Assert.IsNotNull(sh, $"Missing VaultA custom shader '{shaderName}'.");
                Assert.IsFalse(ShaderUtil.ShaderHasError(sh), $"VaultA custom shader '{shaderName}' has compile errors.");
            }

            // 2. Dedicated VaultA sanctuary materials exist and bind exact shaders
            const string matDir = "Assets/_Project/Art/Materials/Environment";
            var expectedMats = new (string fileName, string shaderName)[]
            {
                ("Mat_VaultA_GodRay.mat", "DeadCells/VaultASanctuaryGodRay2D"),
                ("Mat_VaultA_StainedGlass.mat", "DeadCells/VaultAStainedGlass2D"),
                ("Mat_VaultA_CathedralBackdrop.mat", "DeadCells/VaultAStainedGlass2D"),
                ("Mat_VaultA_CandleFlame.mat", "DeadCells/VaultACandleFlame2D"),
                ("Mat_VaultA_BannerSway.mat", "DeadCells/VertexSway2D"),
                ("Mat_VaultA_IvySway.mat", "DeadCells/VertexSway2D"),
                ("Mat_VaultA_SanctuaryMist.mat", "DeadCells/GroundMist2D"),
                ("Mat_VaultA_PrisonMistSpill.mat", "DeadCells/GroundMist2D"),
            };
            foreach (var spec in expectedMats)
            {
                Material m = AssetDatabase.LoadAssetAtPath<Material>($"{matDir}/{spec.fileName}");
                Assert.IsNotNull(m, $"Missing VaultA material '{spec.fileName}'.");
                Assert.IsNotNull(m.shader, $"Material '{spec.fileName}' has null shader.");
                Assert.AreEqual(spec.shaderName, m.shader.name, $"Material '{spec.fileName}' shader mismatch.");
            }

            // 2b. Verify configurable shader parameters (no hardcoded god-ray coordinates, wick-pinned candle arch, dual stained-glass modes)
            Material godRayMat = AssetDatabase.LoadAssetAtPath<Material>($"{matDir}/Mat_VaultA_GodRay.mat");
            Vector4 portraitBounds = godRayMat.GetVector("_PortraitBounds");
            Assert.AreEqual(190.0f, portraitBounds.x, 0.1f, "Mat_VaultA_GodRay._PortraitBounds.x must center on WallTapestry_04.");
            Assert.AreEqual(37.6f, portraitBounds.y, 0.1f, "Mat_VaultA_GodRay._PortraitBounds.y must center on WallTapestry_04.");
            Assert.GreaterOrEqual(portraitBounds.z, 3.5f, "Mat_VaultA_GodRay._PortraitBounds.z must cover portrait half-width.");
            Assert.GreaterOrEqual(portraitBounds.w, 4.8f, "Mat_VaultA_GodRay._PortraitBounds.w must cover portrait half-height.");
            Assert.GreaterOrEqual(godRayMat.GetFloat("_TapestryClearance"), 0.80f, "Portrait interior clearance must keep WallTapestry_04 haze-free.");

            Material backdropMat = AssetDatabase.LoadAssetAtPath<Material>($"{matDir}/Mat_VaultA_CathedralBackdrop.mat");
            Assert.AreEqual(1.0f, backdropMat.GetFloat("_GlassMode"), 0.01f, "Mat_VaultA_CathedralBackdrop must use Mode 1 (sapphire side bays).");

            Material flameMat = AssetDatabase.LoadAssetAtPath<Material>($"{matDir}/Mat_VaultA_CandleFlame.mat");
            Assert.Greater(flameMat.GetFloat("_CenterWickV"), 0.85f, "Mat_VaultA_CandleFlame must pin center wick V baseline.");
            Assert.Greater(flameMat.GetFloat("_ArchDrop"), 0.25f, "Mat_VaultA_CandleFlame must match arched outer candle wick heights.");
            Assert.Greater(flameMat.GetFloat("_FlameHeightV"), 0.04f, "Mat_VaultA_CandleFlame must define positive flame V height span.");

            // 3. All 12 lit/glass VaultA sprites have Point Uncompressed NormalMaps bound as _NormalMap + CandleFlames (unclipped!) + UiFrame9Slice
            const string spriteDir = "Assets/_Project/Art/Environment/Prison/Sprites";
            const string normalDir = "Assets/_Project/Art/Environment/Prison/Normals";
            string[] normalSprites =
            {
                "VaultA_CathedralBackdrop.png",
                "VaultA_SunArchWindow.png",
                "VaultA_SandstoneColumn.png",
                "VaultA_RoyalBanner.png",
                "VaultA_Candelabra.png",
                "VaultA_AltarDais.png",
                "VaultA_HangingIvy.png",
                "VaultA_StonePlinth.png",
                "VaultA_RoyalCarpet.png",
                "VaultA_MossFlowers.png",
                "VaultA_CrackedWallPatch.png",
                "VaultA_DarkFissure.png",
            };
            foreach (string fileName in normalSprites)
            {
                string spPath = $"{spriteDir}/{fileName}";
                string stem = Path.GetFileNameWithoutExtension(fileName);
                string normPath = $"{normalDir}/{stem}_n.png";

                Texture2D normTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normPath);
                Assert.IsNotNull(normTex, $"Missing VaultA normal map '{normPath}'.");
                var normImp = AssetImporter.GetAtPath(normPath) as TextureImporter;
                Assert.IsNotNull(normImp);
                Assert.AreEqual(TextureImporterType.NormalMap, normImp.textureType, normPath);
                Assert.AreEqual(FilterMode.Point, normImp.filterMode, normPath);
                Assert.AreEqual(TextureImporterCompression.Uncompressed, normImp.textureCompression, normPath);
                Assert.IsFalse(normImp.mipmapEnabled, normPath);

                var spImp = AssetImporter.GetAtPath(spPath) as TextureImporter;
                Assert.IsNotNull(spImp);
                bool bound = spImp.secondarySpriteTextures != null &&
                             spImp.secondarySpriteTextures.Any(t => t.name == "_NormalMap" && t.texture == normTex);
                Assert.IsTrue(bound, $"Sprite '{spPath}' must bind '{normPath}' as secondary '_NormalMap'.");
            }

            string flamePath = $"{spriteDir}/VaultA_CandleFlames.png";
            var flameImp = AssetImporter.GetAtPath(flamePath) as TextureImporter;
            Assert.IsNotNull(flameImp, "Missing VaultA_CandleFlames.png importer.");
            Assert.AreEqual(24f, flameImp.spritePixelsPerUnit, 0.01f);
            Assert.AreEqual(FilterMode.Point, flameImp.filterMode);

            // Guard against center candle flame top-edge clipping (top 3 PNG rows must stay alpha == 0)
            Texture2D flameTex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            try
            {
                Assert.IsTrue(ImageConversion.LoadImage(flameTex, File.ReadAllBytes(flamePath), false));
                Color32[] fpx = flameTex.GetPixels32();
                int topEdgeOpaque = 0;
                for (int y = flameTex.height - 3; y < flameTex.height; y++)
                {
                    for (int x = 0; x < flameTex.width; x++)
                    {
                        if (fpx[y * flameTex.width + x].a > 0)
                            topEdgeOpaque++;
                    }
                }
                Assert.AreEqual(0, topEdgeOpaque, "VaultA_CandleFlames.png top 3 rows must remain transparent (zero flame-tip clipping).");
            }
            finally
            {
                Object.DestroyImmediate(flameTex);
            }

            // 9-slice Gothic pixel-art UI frame asset
            var uiFrameImp = AssetImporter.GetAtPath($"{spriteDir}/VaultA_UiFrame9Slice.png") as TextureImporter;
            Assert.IsNotNull(uiFrameImp, "Missing VaultA_UiFrame9Slice.png importer.");
            Assert.AreEqual(24f, uiFrameImp.spritePixelsPerUnit, 0.01f);
            Assert.AreEqual(FilterMode.Point, uiFrameImp.filterMode);
            Assert.AreEqual(new Vector4(14f, 14f, 14f, 14f), uiFrameImp.spriteBorder, "VaultA_UiFrame9Slice must configure 14px 9-slice borders.");

            // 4. VaultA.prefab wires custom shaders, clears stray TM_VaultDecals, sorts mist/carpet cleanly, and obeys A12 volumetric cap (<= 0.10f)
            var vaultPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Features/NhaGiamGiengChuong/Rooms/VaultA.prefab");
            Assert.IsNotNull(vaultPrefab, "Missing VaultA.prefab.");

            var decalTm = vaultPrefab.GetComponentsInChildren<Tilemap>(true).Single(t => t.name == "TM_VaultDecals");
            var decalRend = decalTm.GetComponent<TilemapRenderer>();
            Assert.Less(decalRend.sortingOrder, -19, "TM_VaultDecals must stay strictly behind VaultA_CathedralBackdrop (-19).");
            Assert.AreEqual(0, decalTm.GetUsedTilesCount(), "TM_VaultDecals must contain zero Prison moss decals over the cathedral.");

            SpriteRenderer FindSr(string name) =>
                vaultPrefab.GetComponentsInChildren<SpriteRenderer>(true).Single(sr => sr.name == name);

            Assert.AreEqual("Mat_VaultA_CathedralBackdrop", FindSr("VaultA_CathedralBackdrop").sharedMaterial.name);
            Assert.AreEqual("Mat_VaultA_StainedGlass", FindSr("VaultA_Skylight").sharedMaterial.name);
            Assert.AreEqual("Mat_VaultA_BannerSway", FindSr("VaultA_Banner_West").sharedMaterial.name);
            Assert.AreEqual("Mat_VaultA_BannerSway", FindSr("VaultA_Banner_East").sharedMaterial.name);
            Assert.AreEqual("Mat_VaultA_IvySway", FindSr("VaultA_Ivy_TopL").sharedMaterial.name);
            Assert.AreEqual("Mat_VaultA_CandleFlame", FindSr("VaultA_CandleFlames_W").sharedMaterial.name);
            Assert.AreEqual("Mat_VaultA_CandleFlame", FindSr("VaultA_CandleFlames_E").sharedMaterial.name);
            Assert.AreEqual("Mat_VaultA_GodRay", FindSr("VaultA_GodrayMain").sharedMaterial.name);
            Assert.AreEqual("Mat_VaultA_SanctuaryMist", FindSr("VaultA_SanctuaryMist").sharedMaterial.name);
            Assert.AreEqual("Background", FindSr("VaultA_SanctuaryMist").sortingLayerName,
                "VaultA_SanctuaryMist must sort on Background behind Actors so player silhouette stays crisp.");
            Assert.AreEqual("Background", FindSr("VaultA_ReturnMistSpill").sortingLayerName,
                "VaultA_ReturnMistSpill must sort on Background behind Actors.");

            var carpetRenderers = vaultPrefab.GetComponentsInChildren<SpriteRenderer>(true)
                .Where(sr => sr.name.StartsWith("VaultA_Carpet_", StringComparison.Ordinal))
                .ToArray();
            Assert.AreEqual(4, carpetRenderers.Length, "VaultA nave runner must span symmetrically on both West and East wings.");
            foreach (var csr in carpetRenderers)
            {
                Assert.AreEqual("Background", csr.sortingLayerName);
                Assert.Less(csr.sortingOrder, FindSr("VaultA_Candelabra_W").sortingOrder,
                    "VaultA_RoyalCarpet must sort behind candelabra tripod feet.");
            }

            var lights = vaultPrefab.GetComponentsInChildren<Light2D>(true).ToDictionary(l => l.name);
            Assert.IsTrue(lights.ContainsKey("VaultA_SkylightSunKey"));
            Assert.IsTrue(lights.ContainsKey("VaultA_TapestrySpotlight"));
            Assert.IsTrue(lights.ContainsKey("VaultA_WingTwilight_W"));
            Assert.IsTrue(lights.ContainsKey("VaultA_WingTwilight_E"));
            Assert.IsTrue(lights.ContainsKey("VaultA_ReturnFissureSpill"));
            Assert.Greater(lights["VaultA_WingTwilight_W"].color.b, lights["VaultA_WingTwilight_W"].color.r,
                "Wing twilight fill must maintain cool-fill polarity (blue > red) against warm central key.");
            Assert.Greater(lights["VaultA_SkylightSunKey"].color.r, lights["VaultA_SkylightSunKey"].color.b,
                "Skylight sun key must maintain warm-key polarity (red > blue).");
            foreach (var l in lights.Values)
            {
                if (l.volumetricEnabled)
                    Assert.LessOrEqual(l.volumeIntensity, 0.10f + 1e-4f, $"VaultA volumetric light '{l.name}' must obey A12 <= 0.10f cap.");
            }

            // 5. Verify scene UI uses 9-slice pixel-art frame and DismissHint >= 16px (style-bible min_body_px)
            EditorSceneManager.OpenScene(Assets.GeometryAuditHelper.ScenePath, OpenSceneMode.Single);
            var sceneInscription = Object.FindAnyObjectByType<WallInscription>(FindObjectsInactive.Include);
            Assert.IsNotNull(sceneInscription);
            var bannerFrame = sceneInscription.BannerRoot.transform.Find("OuterGoldFrame")?.GetComponent<Image>();
            Assert.IsNotNull(bannerFrame);
            Assert.IsNotNull(bannerFrame.sprite, "InscriptionBanner OuterGoldFrame must bind VaultA_UiFrame9Slice sprite.");
            Assert.AreEqual("VaultA_UiFrame9Slice", bannerFrame.sprite.name);
            Assert.AreEqual(Image.Type.Sliced, bannerFrame.type);
            Assert.GreaterOrEqual(bannerFrame.pixelsPerUnitMultiplier, 2.0f, "Banner 9-slice border PPU multiplier must keep borders crisp without overlapping text.");

            var promptFrame = sceneInscription.PromptIndicator.transform.Find("OuterGoldFrame")?.GetComponent<Image>();
            Assert.IsNotNull(promptFrame);
            Assert.IsNotNull(promptFrame.sprite, "PromptIndicator OuterGoldFrame must bind VaultA_UiFrame9Slice sprite.");
            Assert.AreEqual("VaultA_UiFrame9Slice", promptFrame.sprite.name);
            Assert.AreEqual(Image.Type.Sliced, promptFrame.type);
            Assert.GreaterOrEqual(promptFrame.pixelsPerUnitMultiplier, 4.0f, "Prompt 9-slice border PPU multiplier must keep borders crisp inside 58px badge height.");

            var dismissText = sceneInscription.BannerRoot.transform.Find("DismissHint")?.GetComponent<Text>();
            Assert.IsNotNull(dismissText);
            Assert.GreaterOrEqual(dismissText.fontSize, 16, "DismissHint must obey style-bible.yaml min_body_px: 16.");

            // 6. Verify West return-fissure prompt badge ([E] Quay lại) binds 9-slice frame and ReturnFissureSpill legibility
            var returnLight = lights["VaultA_ReturnFissureSpill"];
            Assert.Greater(returnLight.color.b, returnLight.color.r, "VaultA_ReturnFissureSpill must preserve cool teal dungeon polarity.");
            Assert.GreaterOrEqual(returnLight.intensity, 1.0f, "VaultA_ReturnFissureSpill must illuminate the far-west return fissure clearly.");
            Assert.LessOrEqual(returnLight.intensity, 1.50f, "VaultA_ReturnFissureSpill must obey A12 intensity <= 1.50f cap.");
            Assert.GreaterOrEqual(returnLight.pointLightOuterRadius, 5.5f, "VaultA_ReturnFissureSpill outer radius must span the west fissure alcove.");
            Assert.LessOrEqual(returnLight.volumeIntensity, 0.08f + 1e-4f, "VaultA_ReturnFissureSpill volumetric intensity must stay <= 0.08f.");

            var sceneEntry = Object.FindObjectsByType<PassageTransition>(FindObjectsInactive.Include)
                .Single(p => p.name == "I22_VaultA_Entry");
            var sceneExit = Object.FindObjectsByType<PassageTransition>(FindObjectsInactive.Include)
                .Single(p => p.name == "I23_VaultA_Exit");
            var exitPromptFrame = sceneExit.PromptIndicator.transform.Find("OuterGoldFrame")?.GetComponent<Image>();
            Assert.IsNotNull(exitPromptFrame);
            Assert.IsNotNull(exitPromptFrame.sprite, "I23_VaultA_Exit prompt must bind VaultA_UiFrame9Slice.");
            Assert.AreEqual("VaultA_UiFrame9Slice", exitPromptFrame.sprite.name);
            Assert.AreEqual(Image.Type.Sliced, exitPromptFrame.type);
            var exitLabel = sceneExit.PromptIndicator.transform.Find("ActionLabel")?.GetComponent<Text>();
            Assert.IsNotNull(exitLabel);
            Assert.AreEqual("Quay lại", exitLabel.text);

            // Guard against world-space Canvas RectTransform anchoredPosition collapse to floor level (0, 0)
            foreach (var (label, rootTr, promptGo) in new (string, Transform, GameObject)[]
            {
                ("I22_VaultA_Entry", sceneEntry.transform, sceneEntry.PromptIndicator),
                ("I23_VaultA_Exit", sceneExit.transform, sceneExit.PromptIndicator),
                ("I24_VaultA_Inscription", sceneInscription.transform, sceneInscription.PromptIndicator),
            })
            {
                var pRect = promptGo.GetComponent<RectTransform>();
                Assert.IsNotNull(pRect, $"[{label}] PromptIndicator must have a RectTransform.");
                Assert.GreaterOrEqual(pRect.anchoredPosition.y, 2.2f,
                    $"[{label}] PromptIndicator anchoredPosition.y ({pRect.anchoredPosition.y:F2}) must float cleanly above floor/player.");
                Assert.GreaterOrEqual(promptGo.transform.position.y, rootTr.position.y + 2.2f,
                    $"[{label}] PromptIndicator world Y ({promptGo.transform.position.y:F2}) must sit >= 2.2u above root ({rootTr.position.y:F2}).");
            }
        }

        [Test]
        public void VaultAShaders_ZeroIntraFlamePhaseSeam_AndMirroredGarlandsUnifiedWindDirection()
        {
            // 1. VaultACandleFlame2D must compute per-object candelabra seed in Vert (not per-fragment floor(worldXY.x))
            const string flameShaderPath = "Assets/_Project/Art/Shaders/VaultACandleFlame2D.shader";
            string flameSource = File.ReadAllText(flameShaderPath);
            StringAssert.Contains("TransformObjectToWorld(float3(0.0, 0.0, 0.0))", flameSource,
                "VaultACandleFlame2D must compute the candelabra world seed once per object origin in Vert.");
            StringAssert.DoesNotContain("floor(input.worldXY.x", flameSource,
                "VaultACandleFlame2D must not quantize per-fragment worldXY.x inside Frag (prevents intra-flame phase seam).");
            Shader flameShader = Shader.Find("DeadCells/VaultACandleFlame2D");
            Assert.IsNotNull(flameShader);
            Assert.IsFalse(ShaderUtil.ShaderHasError(flameShader), "VaultACandleFlame2D must compile with zero errors.");

            // 2. Every connected flame in VaultA_CandleFlames.png (even padded by +/- _SwayAmount) must stay strictly within one floor(u * 5) bucket
            const string flameSpritePath = "Assets/_Project/Art/Environment/Prison/Sprites/VaultA_CandleFlames.png";
            Material flameMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/Environment/Mat_VaultA_CandleFlame.mat");
            Assert.IsNotNull(flameMat);
            float swayPad = flameMat.GetFloat("_SwayAmount");

            Texture2D flameTex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            try
            {
                Assert.IsTrue(ImageConversion.LoadImage(flameTex, File.ReadAllBytes(flameSpritePath), false));
                Color32[] pixels = flameTex.GetPixels32();
                int w = flameTex.width;
                int h = flameTex.height;
                var flameSpans = new List<(int xMin, int xMax)>();
                int spanStart = -1;
                for (int x = 0; x < w; x++)
                {
                    bool colOpaque = false;
                    for (int y = 0; y < h; y++)
                    {
                        if (pixels[y * w + x].a > 0)
                        {
                            colOpaque = true;
                            break;
                        }
                    }
                    if (colOpaque && spanStart < 0)
                        spanStart = x;
                    else if (!colOpaque && spanStart >= 0)
                    {
                        flameSpans.Add((spanStart, x - 1));
                        spanStart = -1;
                    }
                }
                if (spanStart >= 0)
                    flameSpans.Add((spanStart, w - 1));

                Assert.AreEqual(5, flameSpans.Count, "VaultA_CandleFlames.png must contain exactly 5 distinct candle flames.");
                for (int i = 0; i < flameSpans.Count; i++)
                {
                    float uMin = Mathf.Clamp01(flameSpans[i].xMin / (float)w - swayPad);
                    float uMax = Mathf.Clamp01(((flameSpans[i].xMax + 1) / (float)w) + swayPad - 1e-5f);
                    int slotMin = Mathf.Min(Mathf.FloorToInt(uMin * 5f), 4);
                    int slotMax = Mathf.Min(Mathf.FloorToInt(uMax * 5f), 4);
                    Assert.AreEqual(slotMin, slotMax,
                        $"Flame {i} (px [{flameSpans[i].xMin}..{flameSpans[i].xMax}], sway-padded u [{uMin:F4}..{uMax:F4}]) crosses a floor(u*5) phase boundary.");
                }
            }
            finally
            {
                Object.DestroyImmediate(flameTex);
            }

            // 3. West and East candelabra instances in VaultA.prefab produce distinct per-object world seeds
            var vaultPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Features/NhaGiamGiengChuong/Rooms/VaultA.prefab");
            Assert.IsNotNull(vaultPrefab);
            Transform flameW = vaultPrefab.GetComponentsInChildren<Transform>(true).Single(t => t.name == "VaultA_CandleFlames_W");
            Transform flameE = vaultPrefab.GetComponentsInChildren<Transform>(true).Single(t => t.name == "VaultA_CandleFlames_E");
            Assert.AreNotEqual(
                Mathf.FloorToInt(flameW.position.x * 0.5f),
                Mathf.FloorToInt(flameE.position.x * 0.5f),
                "West and East candelabras must evaluate distinct per-object world seeds.");

            // 4. VertexSway2D compensates negative X object scale in both Universal2D and NormalsRendering passes
            const string swayShaderPath = "Assets/_Project/Art/Shaders/VertexSway2D.shader";
            string swaySource = File.ReadAllText(swayShaderPath);
            int signChecks = 0;
            int idx = 0;
            while ((idx = swaySource.IndexOf("_m00 < 0.0", idx, StringComparison.Ordinal)) >= 0)
            {
                signChecks++;
                idx += "_m00 < 0.0".Length;
            }
            Assert.GreaterOrEqual(signChecks, 2,
                "VertexSway2D must compensate negative X object scale in both LitVertex and NormalsRenderingVertex passes.");
            Shader swayShader = Shader.Find("DeadCells/VertexSway2D");
            Assert.IsNotNull(swayShader);
            Assert.IsFalse(ShaderUtil.ShaderHasError(swayShader), "VertexSway2D must compile with zero errors.");

            // Verify mirrored garlands in VaultA.prefab use Mat_VaultA_IvySway (DeadCells/VertexSway2D)
            foreach (string ivyName in new[] { "VaultA_Ivy_TopR", "VaultA_Ivy_CeilE" })
            {
                var ivySr = vaultPrefab.GetComponentsInChildren<SpriteRenderer>(true).Single(sr => sr.name == ivyName);
                Assert.Less(ivySr.transform.localScale.x, 0f, $"{ivyName} is mirrored on X.");
                Assert.AreEqual("DeadCells/VertexSway2D", ivySr.sharedMaterial.shader.name);
            }
        }

        [Test]
        public void VaultAShaders_CompileCleanlyForWebGLGles3_AndVerifyLiveGpuMotion()
        {
            // 1. Real Unity GLES3x / WebGL compilation across all passes and instancing variants for all 4 touched shaders
            string[] shaderNames =
            {
                "DeadCells/VaultACandleFlame2D",
                "DeadCells/VaultAStainedGlass2D",
                "DeadCells/VaultASanctuaryGodRay2D",
                "DeadCells/VertexSway2D",
            };
            string[][] keywordSets =
            {
                Array.Empty<string>(),
                new[] { "INSTANCING_ON" },
            };

            foreach (string sName in shaderNames)
            {
                Shader sh = Shader.Find(sName);
                Assert.IsNotNull(sh, $"Missing shader '{sName}'.");
                Assert.IsFalse(ShaderUtil.ShaderHasError(sh), $"Shader '{sName}' has active-platform compile errors.");

                ShaderData shaderData = ShaderUtil.GetShaderData(sh);
                Assert.IsNotNull(shaderData, $"Missing ShaderData for '{sName}'.");
                ShaderData.Subshader sub = shaderData.ActiveSubshader;
                Assert.IsNotNull(sub, $"Missing ActiveSubshader for '{sName}'.");
                Assert.Greater(sub.PassCount, 0, $"Shader '{sName}' has zero passes.");

                for (int p = 0; p < sub.PassCount; p++)
                {
                    ShaderData.Pass pass = sub.GetPass(p);
                    foreach (string[] keywords in keywordSets)
                    {
                        string kwLabel = keywords.Length == 0 ? "default" : string.Join(",", keywords);
                        foreach (var stage in new[] { UnityEditor.Rendering.ShaderType.Vertex, UnityEditor.Rendering.ShaderType.Fragment })
                        {
                            var compiled = pass.CompileVariant(
                                stage,
                                keywords,
                                UnityEditor.Rendering.ShaderCompilerPlatform.GLES3x,
                                BuildTarget.WebGL);
                            Assert.IsTrue(compiled.Success,
                                $"Shader '{sName}' Pass[{p}] {stage} [{kwLabel}] failed GLES3x/WebGL compilation.");
                            foreach (var msg in compiled.Messages)
                            {
                                Assert.AreNotEqual(UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error, msg.severity,
                                    $"GLES3x/WebGL error in '{sName}' Pass[{p}] {stage} [{kwLabel}] line {msg.line}: {msg.message}");
                                Assert.AreNotEqual(UnityEditor.Rendering.ShaderCompilerMessageSeverity.Warning, msg.severity,
                                    $"GLES3x/WebGL warning in '{sName}' Pass[{p}] {stage} [{kwLabel}] line {msg.line}: {msg.message}");
                            }
                        }
                    }
                }
            }

            // 2. Cross-API sampler_MainTex hygiene & UV-space sprite safety tags
            foreach (string relPath in new[]
            {
                "Assets/_Project/Art/Shaders/VaultACandleFlame2D.shader",
                "Assets/_Project/Art/Shaders/VaultAStainedGlass2D.shader",
                "Assets/_Project/Art/Shaders/VaultASanctuaryGodRay2D.shader",
            })
            {
                string src = File.ReadAllText(relPath);
                StringAssert.DoesNotContain("sampler_point_clamp", src,
                    $"'{relPath}' should bind cross-API sampler_MainTex instead of inline sampler_point_clamp for WebGL/GLES3 parity.");
                StringAssert.Contains("\"CanUseSpriteAtlas\" = \"False\"", src,
                    $"'{relPath}' relies on full-rect [0..1] UVs and must disable SpriteAtlas packing.");
            }
            StringAssert.Contains("\"DisableBatching\" = \"True\"",
                File.ReadAllText("Assets/_Project/Art/Shaders/VaultACandleFlame2D.shader"),
                "VaultACandleFlame2D must set DisableBatching=True so legacy CPU dynamic batching cannot flatten object origin world X.");

            // Confirm sprites sampled via sampler_MainTex enforce FilterMode.Point + TextureWrapMode.Clamp
            foreach (string spName in new[]
            {
                "VaultA_CandleFlames.png",
                "VaultA_SunArchWindow.png",
                "VaultA_CathedralBackdrop.png",
                "VaultA_SunbeamShaft.png",
            })
            {
                string spPath = $"Assets/_Project/Art/Environment/Prison/Sprites/{spName}";
                var imp = AssetImporter.GetAtPath(spPath) as TextureImporter;
                Assert.IsNotNull(imp, $"Missing importer for '{spPath}'.");
                Assert.AreEqual(FilterMode.Point, imp.filterMode, spPath);
                Assert.AreEqual(TextureWrapMode.Clamp, imp.wrapMode, spPath);
            }

            // 3. Live GPU verification (executed whenever a real graphics device is present, e.g. -force-d3d11)
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                return;

            var flameSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/Environment/Prison/Sprites/VaultA_CandleFlames.png");
            var flameMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/Environment/Mat_VaultA_CandleFlame.mat");
            var ivySprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/Environment/Prison/Sprites/VaultA_HangingIvy.png");
            var ivyMatSrc = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/Environment/Mat_VaultA_IvySway.mat");
            Assert.IsNotNull(flameSprite);
            Assert.IsNotNull(flameMat);
            Assert.IsNotNull(ivySprite);
            Assert.IsNotNull(ivyMatSrc);

            const int probeLayer = 31;
            var camGo = Track(new GameObject("VaultAGpuMotionProbeCam"));
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.cullingMask = 1 << probeLayer;
            cam.nearClipPlane = -10f;
            cam.farClipPlane = 10f;

            var rt = new RenderTexture(512, 256, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.Create();
            var readTex = new Texture2D(512, 256, TextureFormat.RGBA32, false);
            var ivyMatTest = new Material(ivyMatSrc);
            try
            {
                cam.targetTexture = rt;

                // 3a. Exact integer-pixel comparison of W (x=184) vs E (x=196) candelabras on identical Background/-9 sorting
                var wGo = Track(new GameObject("GpuProbeFlameW"));
                wGo.layer = probeLayer;
                wGo.transform.position = new Vector3(184.0f, 31.0f, 0f);
                var wSr = wGo.AddComponent<SpriteRenderer>();
                wSr.sprite = flameSprite;
                wSr.sharedMaterial = flameMat;
                wSr.sortingLayerName = "Background";
                wSr.sortingOrder = -9;

                var eGo = Track(new GameObject("GpuProbeFlameE"));
                eGo.layer = probeLayer;
                eGo.transform.position = new Vector3(196.0f, 31.0f, 0f);
                var eSr = eGo.AddComponent<SpriteRenderer>();
                eSr.sprite = flameSprite;
                eSr.sharedMaterial = flameMat;
                eSr.sortingLayerName = "Background";
                eSr.sortingOrder = -9;

                cam.transform.position = new Vector3(190.0f, 32.5f, -5f);
                cam.orthographicSize = 4.0f;
                cam.Render();

                RenderTexture.active = rt;
                readTex.ReadPixels(new Rect(0, 0, 512, 256), 0, 0);
                readTex.Apply(false, false);
                RenderTexture.active = null;

                Color32[] fpx = readTex.GetPixels32();
                int diffPx = 0;
                int wLitPx = 0;
                int eLitPx = 0;
                for (int y = 0; y < 256; y++)
                {
                    for (int dx = -48; dx < 48; dx++)
                    {
                        Color32 cw = fpx[y * 512 + (64 + dx)];
                        Color32 ce = fpx[y * 512 + (448 + dx)];
                        if (cw.r > 10 || cw.g > 10) wLitPx++;
                        if (ce.r > 10 || ce.g > 10) eLitPx++;
                        int delta = Math.Max(Math.Abs(cw.r - ce.r), Math.Max(Math.Abs(cw.g - ce.g), Math.Abs(cw.b - ce.b)));
                        if (delta > 2) diffPx++;
                    }
                }
                Assert.Greater(wLitPx, 80, "West candle flames must render visibly on GPU.");
                Assert.Greater(eLitPx, 80, "East candle flames must render visibly on GPU.");
                Assert.Greater(diffPx, 40,
                    "West and East candelabras sharing Background/-9 must retain distinct per-object world seeds on live GPU.");

                wGo.SetActive(false);
                eGo.SetActive(false);

                // 3b. Mirrored garland (localScale.x = -1) must sway in the SAME +X world direction as unmirrored (+1)
                var gLightGo = Track(new GameObject("GpuProbeGlobalLight"));
                gLightGo.layer = probeLayer;
                var gLight = gLightGo.AddComponent<Light2D>();
                gLight.lightType = Light2D.LightType.Global;
                gLight.intensity = 1.5f;
                gLight.color = Color.white;

                // _SwayFrequency=0, _SwayPhaseScale=0.05 -> sin(0.05 * x) > +0.90 across both sprites at x=31.42 and x=38.42
                ivyMatTest.SetFloat("_SwayFrequency", 0.0f);
                ivyMatTest.SetFloat("_SwayPhaseScale", 0.05f);

                var ivyL = Track(new GameObject("GpuProbeIvyL"));
                ivyL.layer = probeLayer;
                ivyL.transform.position = new Vector3(31.4159f, 0f, 0f);
                ivyL.transform.localScale = Vector3.one;
                var ivyLSr = ivyL.AddComponent<SpriteRenderer>();
                ivyLSr.sprite = ivySprite;
                ivyLSr.sharedMaterial = ivyMatTest;
                ivyLSr.sortingLayerName = "Background";
                ivyLSr.sortingOrder = -11;

                var ivyR = Track(new GameObject("GpuProbeIvyR"));
                ivyR.layer = probeLayer;
                ivyR.transform.position = new Vector3(38.4159f, 0f, 0f);
                ivyR.transform.localScale = new Vector3(-1f, 1f, 1f);
                var ivyRSr = ivyR.AddComponent<SpriteRenderer>();
                ivyRSr.sprite = ivySprite;
                ivyRSr.sharedMaterial = ivyMatTest;
                ivyRSr.sortingLayerName = "Background";
                ivyRSr.sortingOrder = -11;

                cam.transform.position = new Vector3(34.9159f, 0f, -5f);
                cam.orthographicSize = 5.0f;

                double MeasureCentroidX(int xStart, int xEnd)
                {
                    Color32[] px = readTex.GetPixels32();
                    double sumW = 0.0;
                    double sumX = 0.0;
                    for (int y = 0; y < 256; y++)
                    {
                        for (int x = xStart; x < xEnd; x++)
                        {
                            Color32 c = px[y * 512 + x];
                            double lum = c.r + c.g + c.b;
                            if (lum > 15.0)
                            {
                                sumW += lum;
                                sumX += x * lum;
                            }
                        }
                    }
                    Assert.Greater(sumW, 1000.0, $"Expected visible garland pixels in x=[{xStart}..{xEnd}).");
                    return sumX / sumW;
                }

                foreach (bool sameOrder in new[] { true, false })
                {
                    ivyRSr.sortingOrder = sameOrder ? -11 : -10;

                    ivyMatTest.SetFloat("_SwayAmplitude", 0.0f);
                    cam.Render();
                    RenderTexture.active = rt;
                    readTex.ReadPixels(new Rect(0, 0, 512, 256), 0, 0);
                    readTex.Apply(false, false);
                    RenderTexture.active = null;
                    double leftBase = MeasureCentroidX(0, 256);
                    double rightBase = MeasureCentroidX(256, 512);

                    ivyMatTest.SetFloat("_SwayAmplitude", 0.8f);
                    cam.Render();
                    RenderTexture.active = rt;
                    readTex.ReadPixels(new Rect(0, 0, 512, 256), 0, 0);
                    readTex.Apply(false, false);
                    RenderTexture.active = null;
                    double leftDelta = MeasureCentroidX(0, 256) - leftBase;
                    double rightDelta = MeasureCentroidX(256, 512) - rightBase;

                    Assert.Greater(leftDelta, 2.0,
                        $"Unmirrored garland must sway +X under positive sin phase (sameOrder={sameOrder}, dX={leftDelta:F2}px).");
                    Assert.Greater(rightDelta, 2.0,
                        $"Mirrored garland (localScale.x=-1) must sway in the SAME +X world direction (sameOrder={sameOrder}, dX={rightDelta:F2}px).");
                }
            }
            finally
            {
                cam.targetTexture = null;
                RenderTexture.active = null;
                Object.DestroyImmediate(ivyMatTest);
                Object.DestroyImmediate(readTex);
                rt.Release();
                Object.DestroyImmediate(rt);
            }
        }

        [Test]
        public void VaultAAudio_DspTwoStageMusic_SpatialAmbience_AndInteractiveSfx_AreWiredAndConfigured()
        {
            const string audioRoot = "Assets/_Project/Features/NhaGiamGiengChuong/Audio";
            (string file, AudioClipLoadType expectedLoadType, bool expectMono)[] expectedAssets =
            {
                ("music_vaulta_sanctuary_intro.ogg", AudioClipLoadType.Streaming, false),
                ("music_vaulta_sanctuary_loop.ogg", AudioClipLoadType.Streaming, false),
                ("amb_vaulta_cathedral_loop.ogg", AudioClipLoadType.Streaming, false),
                ("amb_vaulta_candle_crackle_loop.ogg", AudioClipLoadType.CompressedInMemory, true),
                ("sfx_vaulta_secret_reveal_01.wav", AudioClipLoadType.DecompressOnLoad, false),
                ("sfx_vaulta_passage_enter_01.wav", AudioClipLoadType.DecompressOnLoad, false),
                ("sfx_vaulta_passage_exit_01.wav", AudioClipLoadType.DecompressOnLoad, false),
                ("sfx_vaulta_inscription_open_01.wav", AudioClipLoadType.DecompressOnLoad, false),
                ("sfx_vaulta_inscription_close_01.wav", AudioClipLoadType.DecompressOnLoad, false),
            };

            foreach (var spec in expectedAssets)
            {
                string path = $"{audioRoot}/{spec.file}";
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                Assert.IsNotNull(importer, $"Missing AudioImporter for '{path}'.");
                if (spec.expectedLoadType == AudioClipLoadType.Streaming)
                {
                    Assert.AreEqual(AudioClipLoadType.CompressedInMemory, importer.defaultSampleSettings.loadType, $"WebGL-safe default LoadType on '{path}' must be CompressedInMemory.");
                    Assert.IsTrue(importer.ContainsSampleSettingsOverride("Standalone"), $"'{path}' must define Standalone Streaming override.");
                    Assert.AreEqual(AudioClipLoadType.Streaming, importer.GetOverrideSampleSettings("Standalone").loadType, $"Standalone LoadType on '{path}' must be Streaming.");
                    Assert.IsTrue(importer.loadInBackground, $"Streaming clip '{path}' must enable loadInBackground.");
                }
                else
                {
                    Assert.AreEqual(spec.expectedLoadType, importer.defaultSampleSettings.loadType, $"Unexpected LoadType on '{path}'.");
                }
                Assert.AreEqual(spec.expectMono, importer.forceToMono, $"Unexpected forceToMono on '{path}'.");
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                Assert.IsNotNull(clip, $"Missing AudioClip asset '{path}'.");
                Assert.Greater(clip.length, 0.3f, $"Clip '{path}' must have valid non-zero duration.");
            }

            var introClip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{audioRoot}/music_vaulta_sanctuary_intro.ogg");
            var loopClip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{audioRoot}/music_vaulta_sanctuary_loop.ogg");
            Assert.AreEqual(10.0f, introClip.length, 0.15f, "Sanctuary intro must match 4 bars @ 72 BPM 3/4 (10.0s).");
            Assert.AreEqual(70.0f, loopClip.length, 0.20f, "Sanctuary main loop must match 28 bars @ 72 BPM 3/4 (70.0s).");

            // Verify VaultA.prefab embeds diegetic cathedral room-tone & twin 3D spatial candle audio
            var vaultPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Features/NhaGiamGiengChuong/Rooms/VaultA.prefab");
            Assert.IsNotNull(vaultPrefab);
            var ambTr = vaultPrefab.transform.Find("Art/VaultA_CathedralAmbience");
            Assert.IsNotNull(ambTr, "VaultA.prefab must include VaultA_CathedralAmbience.");
            var ambSrc = ambTr.GetComponent<AudioSource>();
            Assert.IsNotNull(ambSrc);
            Assert.IsNotNull(ambSrc.clip);
            Assert.IsTrue(ambSrc.loop && ambSrc.playOnAwake);
            Assert.AreEqual(0f, ambSrc.spatialBlend, 0.001f);

            foreach (string candleName in new[] { "Art/VaultA_CandleAudio_W", "Art/VaultA_CandleAudio_E" })
            {
                var cTr = vaultPrefab.transform.Find(candleName);
                Assert.IsNotNull(cTr, $"VaultA.prefab missing spatial candle audio '{candleName}'.");
                var cSrc = cTr.GetComponent<AudioSource>();
                Assert.IsNotNull(cSrc);
                Assert.IsNotNull(cSrc.clip);
                Assert.IsTrue(cSrc.loop && cSrc.playOnAwake);
                Assert.AreEqual(1f, cSrc.spatialBlend, 0.001f, $"'{candleName}' must be 3D spatialized.");
            }

            // Verify live scene wiring (DSP 2-stage Intro -> Loop + 5 bespoke interactive SFX)
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/NhaGiamGiengChuong.unity", OpenSceneMode.Single);
            var seq = Object.FindAnyObjectByType<ChamberFramingSequence>(FindObjectsInactive.Include);
            Assert.IsNotNull(seq);
            Assert.IsNotNull(seq.IntroAudio, "ChamberFramingSequence must wire VaultA_IntroAudio for DSP PlayScheduled handoff.");
            Assert.AreEqual("music_vaulta_sanctuary_intro", seq.IntroAudio.clip.name);
            Assert.AreEqual("music_vaulta_sanctuary_loop", seq.ChamberAudio.clip.name);

            var masonry = Object.FindAnyObjectByType<CrackedMasonry>(FindObjectsInactive.Include);
            Assert.IsNotNull(masonry);
            Assert.IsNotNull(masonry.SecretRevealClip, "CrackedMasonry must wire sfx_vaulta_secret_reveal_01.");

            var passages = Object.FindObjectsByType<PassageTransition>(FindObjectsInactive.Include);
            foreach (var p in passages)
                Assert.IsNotNull(p.TransitionSfx, $"PassageTransition '{p.name}' must wire transition SFX.");

            var ins = Object.FindAnyObjectByType<WallInscription>(FindObjectsInactive.Include);
            Assert.IsNotNull(ins);
            Assert.IsNotNull(ins.OpenSfx, "WallInscription must wire OpenSfx.");
            Assert.IsNotNull(ins.CloseSfx, "WallInscription must wire CloseSfx.");
            var sfxAudioGo = GameObject.Find("VaultA_SfxAudio");
            var uiAudioGo = GameObject.Find("VaultA_UiAudio");
            Assert.IsNotNull(sfxAudioGo, "Scene must contain VaultA_SfxAudio.");
            Assert.IsNotNull(uiAudioGo, "Scene must contain isolated VaultA_UiAudio so UI pitch jitter never leaks onto gameplay SFX.");
            Assert.AreNotSame(sfxAudioGo, uiAudioGo);
        }

        [Test]
        public void VaultAMergeGuards_MasterAudioMixerGroups_ZeroLightShadows_AndWebGlAudioOverrides()
        {
            // 1. Cutscene Sandbox Contract constants preserved alongside DSP audio handoff
            Assert.AreEqual(0.6f, ChamberFramingSequence.SkipHoldSeconds, 0.001f);
            Assert.AreEqual(0.5f, ChamberFramingSequence.PostCutsceneGraceSeconds, 0.001f);

            // 2. WebGL-safe CompressedInMemory defaults + Standalone Streaming overrides on long OGGs + preloadAudioData on short SFX
            const string audioRoot = "Assets/_Project/Features/NhaGiamGiengChuong/Audio";
            foreach (string ogg in new[] { "music_vaulta_sanctuary_intro.ogg", "music_vaulta_sanctuary_loop.ogg", "amb_vaulta_cathedral_loop.ogg" })
            {
                var importer = AssetImporter.GetAtPath($"{audioRoot}/{ogg}") as AudioImporter;
                Assert.IsNotNull(importer, $"Missing importer for {ogg}");
                Assert.AreEqual(AudioClipLoadType.CompressedInMemory, importer.defaultSampleSettings.loadType, $"'{ogg}' default (WebGL-inherited) LoadType must be CompressedInMemory.");
                Assert.IsTrue(importer.ContainsSampleSettingsOverride("Standalone"), $"'{ogg}' must define Standalone Streaming override.");
                Assert.AreEqual(AudioClipLoadType.Streaming, importer.GetOverrideSampleSettings("Standalone").loadType, $"'{ogg}' Standalone override must use Streaming.");
                Assert.IsTrue(importer.loadInBackground, $"'{ogg}' must enable loadInBackground.");
            }
            foreach (string wav in new[] { "sfx_vaulta_secret_reveal_01.wav", "sfx_vaulta_passage_enter_01.wav", "sfx_vaulta_passage_exit_01.wav", "sfx_vaulta_inscription_open_01.wav", "sfx_vaulta_inscription_close_01.wav" })
            {
                var importer = AssetImporter.GetAtPath($"{audioRoot}/{wav}") as AudioImporter;
                Assert.IsNotNull(importer, $"Missing importer for {wav}");
                Assert.IsTrue(importer.defaultSampleSettings.preloadAudioData, $"Short SFX '{wav}' must enable preloadAudioData.");
            }

            // 3. VaultA.prefab: all 3 AudioSources wired to Ambience bus + zero m_ShadowsEnabled lights
            var vaultPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Features/NhaGiamGiengChuong/Rooms/VaultA.prefab");
            Assert.IsNotNull(vaultPrefab);
            foreach (string childPath in new[] { "Art/VaultA_CathedralAmbience", "Art/VaultA_CandleAudio_W", "Art/VaultA_CandleAudio_E" })
            {
                var src = vaultPrefab.transform.Find(childPath)?.GetComponent<AudioSource>();
                Assert.IsNotNull(src, $"Missing AudioSource at VaultA.prefab/{childPath}");
                Assert.IsNotNull(src.outputAudioMixerGroup, $"VaultA.prefab/{childPath} must bind MasterAudioMixer.");
                Assert.AreEqual(AudioSettingsService.GroupAmbience, src.outputAudioMixerGroup.name, $"VaultA.prefab/{childPath} must route to Ambience bus.");
                Assert.LessOrEqual(src.volume, 0.28f, $"VaultA.prefab/{childPath} volume ({src.volume:F2}) must stay calibrated below 0.28 so sanctuary mix never blasts.");
            }
            foreach (var light in vaultPrefab.GetComponentsInChildren<Light2D>(true))
            {
                var so = new SerializedObject(light);
                Assert.IsFalse(so.FindProperty("m_ShadowsEnabled").boolValue, $"VaultA.prefab light '{light.name}' must disable m_ShadowsEnabled.");
            }

            // 4. NhaGiamGiengChuong.unity: all 4 VaultA scene AudioSources routed cleanly + zero shadows + zero banned fonts
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/NhaGiamGiengChuong.unity", OpenSceneMode.Single);
            (string goName, string expectedGroup)[] expectedSceneSources =
            {
                ("VaultA_IntroAudio", AudioSettingsService.GroupMusic),
                ("VaultA_ChamberAudio", AudioSettingsService.GroupMusic),
                ("VaultA_SfxAudio", AudioSettingsService.GroupSfxGameplay),
                ("VaultA_UiAudio", AudioSettingsService.GroupSfxUi),
            };
            foreach (var spec in expectedSceneSources)
            {
                var go = GameObject.Find(spec.goName);
                Assert.IsNotNull(go, $"Missing scene AudioSource '{spec.goName}'.");
                var src = go.GetComponent<AudioSource>();
                Assert.IsNotNull(src);
                Assert.IsNotNull(src.outputAudioMixerGroup, $"'{spec.goName}' must bind MasterAudioMixer.");
                Assert.AreEqual(spec.expectedGroup, src.outputAudioMixerGroup.name, $"'{spec.goName}' routed to wrong mixer group.");
            }
            foreach (var light in Object.FindObjectsByType<Light2D>(FindObjectsInactive.Include))
            {
                var so = new SerializedObject(light);
                Assert.IsFalse(so.FindProperty("m_ShadowsEnabled").boolValue, $"Scene light '{light.name}' must disable m_ShadowsEnabled.");
            }
            foreach (var uiText in Object.FindObjectsByType<Text>(FindObjectsInactive.Include))
            {
                Assert.IsNotNull(uiText.font, $"UI Text '{uiText.name}' must have a non-null font.");
                Assert.IsFalse(uiText.font.name.IndexOf("LegacyRuntime", StringComparison.OrdinalIgnoreCase) >= 0,
                    $"UI Text '{uiText.name}' regressed to banned LegacyRuntime font.");
            }
        }
    }
}
