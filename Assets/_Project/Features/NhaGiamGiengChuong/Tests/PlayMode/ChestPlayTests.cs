using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadCells.CameraSystem;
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
    public sealed class ChestPlayTests : InputTestFixture
    {
        private Keyboard _keyboard;
        private Gamepad _gamepad;

        public override void Setup()
        {
            base.Setup();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _gamepad = InputSystem.AddDevice<Gamepad>();
        }

        public override void TearDown()
        {
            Time.timeScale = 1f;
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator P03_HealingChestI3_WorksViaRealKeyboardAndGamepadInputWithRatAlive()
        {
            // Variant 1: Keyboard E key
            yield return RunChestInputVariant("KeyboardE", useGamepad: false);

            // Variant 2: Gamepad buttonNorth
            yield return RunChestInputVariant("GamepadButtonNorth", useGamepad: true);
        }

        private IEnumerator RunChestInputVariant(string label, bool useGamepad)
        {
            yield return PlayModeTestHelper.LoadLevelScene();

            var run = UnityEngine.Object.FindAnyObjectByType<LevelRunController>();
            var player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            var chest = UnityEngine.Object.FindAnyObjectByType<HealingChest>();
            var ratG = UnityEngine.Object.FindObjectsByType<EnemyController>()
                .Single(e => e.name == "Enemy_Rat_G");
            Assert.IsNotNull(chest, $"[P03/{label}] Missing I3 HealingChest.");
            Assert.AreEqual(25, chest.PaidHealGoldCost);

            yield return PlayModeTestHelper.WaitForPlaying(run);

            // Confirm Rat G is alive throughout
            Assert.IsTrue(ratG.GetComponent<Health>().IsAlive, $"[P03/{label}] Rat G must be alive.");

            // 1. Outside trigger zone: press Interact -> no effect
            PlayModeTestHelper.PositionPlayerAtFeet(player, new Vector2(66f, 0f));
            yield return new WaitForFixedUpdate();
            yield return TapInteract(useGamepad);
            Assert.IsTrue(chest.HasReward, $"[P03/{label}/Outside] Reward untouched.");
            Assert.AreEqual(string.Empty, chest.LastFeedbackMessage);

            // 2. Inside trigger at full flasks: press Interact -> "Bình máu đã đầy", reward preserved
            PlayModeTestHelper.PositionPlayerAtFeet(player, new Vector2(72f, 0f));
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(player.Flasks.MaxFlasks, player.Flasks.CurrentFlasks);

            string feedback = null;
            int heals = 0;
            chest.FeedbackShown += m => feedback = m;
            chest.Healed += () => heals++;

            yield return TapInteract(useGamepad);
            Assert.AreEqual(HealingChest.FullFlasksMessage, feedback, $"[P03/{label}/FullFlasks] Expected 'Bình máu đã đầy'.");
            Assert.IsTrue(chest.HasReward, $"[P03/{label}/FullFlasks] Reward must remain.");
            Assert.AreEqual(0, heals);

            // 3. Drink 1 flask inside trigger -> prompt appears; press Interact -> refills flasks to Max, prompt & glow off
            Assert.IsTrue(player.Health.TakeDamage(new DamageInfo(35, 1, 0f, 0f, false, null)));
            Assert.IsTrue(player.Flasks.TryStartDrink(false));
            Assert.IsTrue(player.Flasks.TickDrink(PlayerFlaskInventory.DrinkDurationSeconds));
            Assert.AreEqual(1, player.Flasks.CurrentFlasks);
            yield return null;
            Assert.IsTrue(chest.PromptVisible, $"[P03/{label}/MissingFlask] Prompt must be visible.");

            yield return TapInteract(useGamepad);
            Assert.AreEqual(player.Flasks.MaxFlasks, player.Flasks.CurrentFlasks, $"[P03/{label}/Refilled] Must restore to Max flasks.");
            Assert.AreEqual(1, heals, $"[P03/{label}/Refilled] Refill count expected=1.");
            Assert.IsTrue(chest.IsConsumed);
            Assert.IsFalse(chest.PromptVisible);
            Assert.IsFalse(chest.GlowVisible);
            Assert.IsTrue(ratG.GetComponent<Health>().IsAlive, $"[P03/{label}/RatAlive] Rat still alive.");

            // 4. The paid option is visible after free stock runs out, but needs sufficient gold.
            Wallet.Reset();
            yield return new WaitForSeconds(0.6f);
            Assert.IsTrue(player.Health.TakeDamage(new DamageInfo(25, 1, 0f, 0f, false, null)));
            Assert.IsTrue(player.Flasks.TryStartDrink(false));
            Assert.IsTrue(player.Flasks.TickDrink(PlayerFlaskInventory.DrinkDurationSeconds));
            int expectedRemainingFlasks = player.Flasks.CurrentFlasks;
            Assert.Less(expectedRemainingFlasks, player.Flasks.MaxFlasks);

            yield return TapInteract(useGamepad);
            Assert.AreEqual(expectedRemainingFlasks, player.Flasks.CurrentFlasks, $"[P03/{label}/SecondSpend] Must stay spent.");
            Assert.AreEqual(1, heals);
            var prompt = chest.PromptIndicator.GetComponentInChildren<Text>(true);
            Assert.IsTrue(chest.PromptVisible);
            Assert.AreEqual("Cần 25 vàng", prompt.text);

            Wallet.AddGold(chest.PaidHealGoldCost);
            yield return null;
            Assert.AreEqual("[E] Hồi bình máu · 25 vàng", prompt.text);
            yield return TapInteract(useGamepad);
            Assert.AreEqual(player.Flasks.MaxFlasks, player.Flasks.CurrentFlasks);
            Assert.AreEqual(2, heals);
            Assert.AreEqual(0, Wallet.Gold);
            Assert.IsFalse(chest.HasPaidHeal);
            Assert.IsFalse(chest.GlowVisible);
        }

        private IEnumerator TapInteract(bool useGamepad)
        {
            // Ensure we are on DynamicUpdate before injecting InputSystem events
            yield return null;
            if (useGamepad)
            {
                Press(_gamepad.buttonNorth);
                yield return null;
                Release(_gamepad.buttonNorth);
                yield return null;
            }
            else
            {
                Press(_keyboard.eKey);
                yield return null;
                Release(_keyboard.eKey);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator P03b_RoomSFlaskCapacityPickup_UpgradesCapacityTo3Of3FullAndCarriesAcrossContinuation()
        {
            RunSession.ClearContinuation();
            yield return PlayModeTestHelper.LoadLevelScene();

            var run = UnityEngine.Object.FindAnyObjectByType<LevelRunController>();
            var player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            var pickup = UnityEngine.Object.FindAnyObjectByType<FlaskCapacityPickup>();
            var flaskHud = UnityEngine.Object.FindAnyObjectByType<PlayerFlaskHud>(FindObjectsInactive.Include);
            Assert.IsNotNull(pickup, "[P03b] Missing Room S I28_FlaskCapacityPickup.");
            Assert.IsNotNull(flaskHud, "[P03b] Missing PlayerFlaskHud on PlayerHUD.");

            yield return PlayModeTestHelper.WaitForPlaying(run);

            Assert.AreEqual(2, player.Flasks.MaxFlasks);
            Assert.AreEqual(2, player.Flasks.CurrentFlasks);

            // Spend 1 flask (1/2) before picking up +1 capacity upgrade
            Assert.IsTrue(player.Health.TakeDamage(new DamageInfo(25, 1, 0f, 0f, false, null)));
            Assert.IsTrue(player.Flasks.TryStartDrink(false));
            Assert.IsTrue(player.Flasks.TickDrink(PlayerFlaskInventory.DrinkDurationSeconds));
            Assert.AreEqual(1, player.Flasks.CurrentFlasks);

            // Wait for Hurt HitStop (0.06s), Hurt state lock (0.20s), and white hit-flash (0.12s) to finish cleanly
            // so Player stands upright in Idle facing the flask (not frozen mid-recoil in stun_00).
            float recoverDeadline = Time.realtimeSinceStartup + 2.0f;
            float minRecoverUntil = Time.realtimeSinceStartup + 0.35f;
            while (Time.realtimeSinceStartup < recoverDeadline &&
                   (Time.realtimeSinceStartup < minRecoverUntil ||
                    Time.timeScale < 0.99f ||
                    string.Equals(player.CurrentState?.GetType().Name, "PlayerHurtState", System.StringComparison.Ordinal)))
            {
                yield return null;
            }

            PlayModeTestHelper.PositionPlayerAtFeet(player, pickup.transform.position + new Vector3(-1.05f, 0f, 0f));
            player.Context?.Face(1);
            yield return new WaitForFixedUpdate();
            yield return null;
            Assert.IsTrue(pickup.PromptVisible, "[P03b] Room S FlaskCapacityPickup prompt must show inside trigger.");

            // Capture Room S Alchemy Lore Room WITH I28_FlaskCapacityPickup bottle + [E] prompt active before pickup
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outDir = Path.Combine(projectRoot, "production/qa/evidence/story-boss-death-phase2");
            Directory.CreateDirectory(outDir);
            string capturePath = Path.Combine(outDir, "13_room_s_flask_pickup.png");
            yield return CapturePrisonRoomShot(Camera.main, player, pickup.transform.position + new Vector3(0f, 2.75f, 0f), capturePath, orthoSize: 4.6f);
            Assert.IsTrue(File.Exists(capturePath), $"Missing Room S capture at {capturePath}");
            Assert.Greater(new FileInfo(capturePath).Length, 10000L, $"Room S capture corrupt/empty: {capturePath}");

            yield return TapInteract(useGamepad: false);
            yield return null;

            Assert.IsTrue(pickup.IsCollected, "[P03b] Pickup must mark IsCollected after [E] press.");
            Assert.AreEqual(3, player.Flasks.MaxFlasks, "[P03b] MaxFlasks must upgrade 2 -> 3.");
            Assert.AreEqual(3, player.Flasks.CurrentFlasks, "[P03b] CurrentFlasks must refill full to 3/3.");
            Assert.AreEqual("3/3", flaskHud.CurrentCountText, "[P03b] PlayerFlaskHud must display 3/3.");
            Assert.IsFalse(pickup.PromptVisible);

            // Verify continuation into Stage 2 preserves 3/3 Flasks cleanly
            try
            {
                Assert.IsTrue(RunSession.TryStageContinuation(RunSession.FirstStagePath, player.CaptureRunProgress()),
                    "[P03b] RunSession.TryStageContinuation must accept Room S progress.");

                AsyncOperation stage2Load = SceneManager.LoadSceneAsync("Main_Level", LoadSceneMode.Single);
                Assert.IsNotNull(stage2Load);
                while (!stage2Load.isDone)
                {
                    yield return null;
                }

                yield return null;
                yield return null;

                var stage2Player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
                Assert.IsNotNull(stage2Player, "[P03b/Stage2] Player missing in Main_Level.");
                Assert.AreEqual(3, stage2Player.Flasks.MaxFlasks, "[P03b/Stage2] MaxFlasks == 3 must persist across Stage 1 -> 2.");
                Assert.AreEqual(3, stage2Player.Flasks.CurrentFlasks, "[P03b/Stage2] CurrentFlasks == 3 must persist across Stage 1 -> 2.");
            }
            finally
            {
                RunSession.ClearContinuation();
            }
        }

        private static IEnumerator CapturePrisonRoomShot(Camera cam, PlayerController player, Vector3 focusWorld, string outputPath, float orthoSize = 7.0f)
        {
            if (cam == null)
            {
                yield break;
            }

            CameraFollow2D camFollow = cam.GetComponent<CameraFollow2D>();
            bool prevFollow = camFollow != null && camFollow.enabled;
            Vector3 prevCamPos = cam.transform.position;
            float prevOrtho = cam.orthographicSize;
            ParallaxLayer2D[] layers = UnityEngine.Object.FindObjectsByType<ParallaxLayer2D>(FindObjectsInactive.Include);
            Canvas[] allCanvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include);
            var savedCanvases = new List<(Canvas canvas, RenderMode mode, Camera worldCam, float planeDist, string layerName, int order)>();
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                antiAliasing = 1
            };
            rt.Create();
            RenderTexture prevTarget = cam.targetTexture;
            RenderTexture prevActive = RenderTexture.active;
            var tex = new Texture2D(1280, 720, TextureFormat.RGBA32, mipChain: false, linear: false);

            try
            {
                if (camFollow != null) camFollow.enabled = false;
                Vector3 camPos = new Vector3(focusWorld.x, focusWorld.y, -10f);
                cam.transform.position = camPos;
                cam.orthographicSize = orthoSize;
                for (int i = 0; i < layers.Length; i++)
                {
                    if (layers[i] != null && layers[i].isActiveAndEnabled) layers[i].UpdateParallax(camPos);
                }

                for (int i = 0; i < allCanvases.Length; i++)
                {
                    Canvas c = allCanvases[i];
                    if (c != null && c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay)
                    {
                        savedCanvases.Add((c, c.renderMode, c.worldCamera, c.planeDistance, c.sortingLayerName, c.sortingOrder));
                        c.renderMode = RenderMode.ScreenSpaceCamera;
                        c.worldCamera = cam;
                        c.planeDistance = 5f;
                        c.sortingLayerName = "Foreground";
                        c.sortingOrder = 100 + c.sortingOrder;
                    }
                }

                Canvas.ForceUpdateCanvases();
                // Allow 2 rendered frames after teleporting camera to Room S so URP 2D updates Light2D frustum culling & PlayerRimLight.
                yield return null;
                yield return null;

                if (player != null && player.Context?.Sprite != null)
                {
                    SpriteRenderer psr = player.Context.Sprite;
                    Debug.Log($"[P03b/Capture] state={player.CurrentState?.GetType().Name} facing={player.Context.FacingDirection} sprite={psr.sprite?.name} layer={psr.sortingLayerName}/{psr.sortingOrder} mat={psr.sharedMaterial?.name} color={psr.color} pos={player.transform.position}");
                }

                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0f, 0f, 1280, 720), 0, 0);
                tex.Apply();
                File.WriteAllBytes(outputPath, tex.EncodeToPNG());
            }
            finally
            {
                for (int i = 0; i < savedCanvases.Count; i++)
                {
                    var s = savedCanvases[i];
                    if (s.canvas != null)
                    {
                        s.canvas.renderMode = s.mode;
                        s.canvas.worldCamera = s.worldCam;
                        s.canvas.planeDistance = s.planeDist;
                        s.canvas.sortingLayerName = s.layerName;
                        s.canvas.sortingOrder = s.order;
                    }
                }

                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                cam.transform.position = prevCamPos;
                cam.orthographicSize = prevOrtho;
                if (camFollow != null) camFollow.enabled = prevFollow;
                rt.Release();
                UnityEngine.Object.Destroy(rt);
                UnityEngine.Object.Destroy(tex);
            }
        }
    }
}
