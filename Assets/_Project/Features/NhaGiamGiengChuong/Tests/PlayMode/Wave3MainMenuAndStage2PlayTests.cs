using System;
using System.Collections;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Core.Audio;
using DeadCells.Enemies;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.Player.StateMachine.States;
using DeadCells.RunFlow;
using DeadCells.VFX;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace DeadCells.NhaGiamGiengChuong.Tests.Play
{
    /// <summary>
    /// Fast deterministic PlayMode smoke tests for Wave 3 MainMenu (Bellwell title, audio persistence,
    /// clean pause state) and Stage 2 Main_Level (Gothic biome look-dev, Rally recovery + HUD, and
    /// Stage2_GothicReliquaryAltar end-to-end flow).
    /// </summary>
    public sealed class Wave3MainMenuAndStage2PlayTests
    {
        private const string MainMenuSceneName = "MainMenu";
        private const string MainMenuScenePath = "Assets/_Project/Scenes/MainMenu.unity";
        private const string MainLevelSceneName = "Main_Level";
        private const string MainLevelScenePath = "Assets/_Project/Scenes/Main_Level.unity";

        private bool _savedAudioPrefs;
        private float _origMasterVolume;
        private float _origMusicVolume;
        private float _origSfxVolume;

        [SetUp]
        public void SetUp()
        {
            _savedAudioPrefs = false;
            Time.timeScale = 1f;
            Wallet.Reset();
            MenuPauseState.ResetOnSingleSceneLoad();
            RunSession.ClearContinuation();
        }

        [TearDown]
        public void TearDown()
        {
            if (_savedAudioPrefs)
            {
                AudioSettingsService.SetBusVolume(AudioBus.Master, _origMasterVolume, savePrefs: true);
                AudioSettingsService.SetBusVolume(AudioBus.Music, _origMusicVolume, savePrefs: true);
                AudioSettingsService.SetBusVolume(AudioBus.SfxGameplay, _origSfxVolume, savePrefs: true);
                _savedAudioPrefs = false;
            }

            Time.timeScale = 1f;
            Wallet.Reset();
            MenuPauseState.ResetOnSingleSceneLoad();
            AudioSettingsService.SetPauseDucked(false);
            DamagePopup.ClearPoolForTests();
            RunSession.ClearContinuation();
        }

        [UnityTest]
        public IEnumerator MainMenu_Bellwell_LoadsCleanly_SettingsPersistsAudio_AndPauseStateClean()
        {
            AudioSettingsService.EnsureInitialized();
            _origMasterVolume = AudioSettingsService.MasterVolume;
            _origMusicVolume = AudioSettingsService.MusicVolume;
            _origSfxVolume = AudioSettingsService.SfxVolume;
            _savedAudioPrefs = true;

            yield return LoadSceneClean(MainMenuSceneName, MainMenuScenePath);
            for (int i = 0; i < 4; i++)
                yield return null;

            Assert.AreEqual(MainMenuSceneName, SceneManager.GetActiveScene().name,
                "MainMenu scene must load as the active scene.");
            Assert.IsNotNull(UnityEngine.Object.FindAnyObjectByType<AudioListener>(),
                "MainMenu must contain an active AudioListener.");
            Assert.IsFalse(MenuPauseState.IsPaused, "MainMenu must start with MenuPauseState.IsPaused == false.");
            Assert.AreEqual(1f, Time.timeScale, 1e-4f, "MainMenu must start with Time.timeScale == 1f.");

            // Verify Bellwell branding (zero legacy DEAD CELLS strings).
            Text[] texts = UnityEngine.Object.FindObjectsByType<Text>(FindObjectsInactive.Include);
            bool foundBellwellTitle = false;
            for (int i = 0; i < texts.Length; i++)
            {
                string label = texts[i] != null ? texts[i].text : null;
                if (string.IsNullOrEmpty(label))
                    continue;
                if (label.IndexOf("BELLWELL", StringComparison.OrdinalIgnoreCase) >= 0)
                    foundBellwellTitle = true;
                Assert.Less(label.IndexOf("DEAD CELLS", StringComparison.OrdinalIgnoreCase), 0,
                    $"Legacy title 'DEAD CELLS' must not appear on MainMenu (found in '{texts[i].name}': '{label}').");
            }
            Assert.IsTrue(foundBellwellTitle, "MainMenu must render the canonical 'BELLWELL' title.");
            Assert.IsNotNull(GameObject.Find("MainMenu_WorldEmbers"),
                "Rebuilt Wave 4 MainMenu must contain MainMenu_WorldEmbers ambient sanctuary embers.");

            // Verify BiomeAudioDirector resolves MainMenu music track and boots cleanly.
            Assert.AreEqual(BiomeAudioDirector.MainMenuMusicResourcePath,
                BiomeAudioDirector.ResolveMusicResourcePathForScene(MainMenuSceneName));
            Assert.IsTrue(BiomeAudioDirector.HasInstance, "BiomeAudioDirector must be active on MainMenu.");
            BiomeAudioDirector director = UnityEngine.Object.FindAnyObjectByType<BiomeAudioDirector>();
            Assert.IsNotNull(director);
            Assert.IsNotNull(director.MusicSource);
            Assert.IsNotNull(director.MusicSource.clip, "MainMenu BiomeAudioDirector must bind mus_mainmenu_bellwell_loop.");

            // Open Settings panel and verify real Slider mutation updates AudioSettingsService & persists to PlayerPrefs.
            Button settingsBtn = FindButtonMatching("Settings", "CaiDat", "Cài đặt", "CÀI ĐẶT");
            Assert.IsNotNull(settingsBtn, "MainMenu must expose a Settings button.");
            settingsBtn.onClick.Invoke();
            yield return null;
            yield return null;

            Slider musicSlider = FindSliderUnderRow("MusicVolumeRow");
            Assert.IsNotNull(musicSlider, "Settings pane must expose a MusicVolumeRow slider.");

            float targetMusicVol = Mathf.Abs(_origMusicVolume - 0.37f) > 0.05f ? 0.37f : 0.63f;
            musicSlider.value = targetMusicVol;
            yield return null;

            Assert.AreEqual(targetMusicVol, AudioSettingsService.MusicVolume, 0.01f,
                "Mutating MusicVolumeRow slider must update AudioSettingsService.MusicVolume.");
            Assert.AreEqual(targetMusicVol, PlayerPrefs.GetFloat(AudioSettingsService.PrefKeyMusic, -1f), 0.01f,
                "Mutating MusicVolumeRow slider must persist to PlayerPrefs.");

            // Restore slider value before teardown.
            musicSlider.value = _origMusicVolume;
            yield return null;
            Assert.AreEqual(_origMusicVolume, AudioSettingsService.MusicVolume, 0.01f);
        }

        [UnityTest]
        public IEnumerator Stage2_MainLevel_GothicBiome_RallyCritAndReliquaryAltar_EndToEndSmoke()
        {
            yield return LoadSceneClean(MainLevelSceneName, MainLevelScenePath);
            for (int i = 0; i < 4; i++)
                yield return null;

            Assert.AreEqual(MainLevelSceneName, SceneManager.GetActiveScene().name,
                "Main_Level scene must load as the active scene.");

            PlayerController player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            Assert.IsNotNull(player, "PlayerController missing in Main_Level.");
            yield return WaitForPlayerReady(player, 8f);
            yield return new WaitForSeconds(0.35f);
            yield return new WaitForFixedUpdate();
            yield return null;

            Assert.IsNotNull(player.Health, "Player Health missing in Main_Level.");
            Assert.IsTrue(player.Health.RallyEnabled, "Player Health must have RallyEnabled == true.");
            PlayerFlameHead flameHead = player.GetComponent<PlayerFlameHead>();
            Assert.IsNotNull(flameHead, "PlayerFlameHead missing on Stage 2 Player.");
            Assert.IsTrue(flameHead.IsFlameVisible, "PlayerFlameHead must be visible in Stage 2 after spawn settles.");
            Assert.IsNotNull(player.GetComponent<GroundedContactShadow2D>(), "GroundedContactShadow2D missing on Stage 2 Player.");

            // Verify Wave 4 Stage 2 Ossuary rebuild replaced legacy GothicDungeon_Cathedral_W2.
            Assert.IsNull(GameObject.Find("GothicDungeon_Cathedral_W2"),
                "Legacy GothicDungeon_Cathedral_W2 must be absent after Wave 4 Ossuary rebuild.");
            GameObject ossuaryRoot = GameObject.Find("Ossuary_Architecture_W4");
            Assert.IsNotNull(ossuaryRoot, "Ossuary_Architecture_W4 missing in Main_Level.");
            Assert.IsTrue(ossuaryRoot.activeInHierarchy, "Ossuary_Architecture_W4 must be active in Main_Level.");

            // Verify Stage2_GothicReliquaryAltar present at scene root with widened trigger width (>= 3.5u).
            GameObject altarGo = GameObject.Find("Stage2_GothicReliquaryAltar");
            Assert.IsNotNull(altarGo, "Stage2_GothicReliquaryAltar missing in Main_Level.");
            Assert.IsNull(altarGo.transform.parent, "Stage2_GothicReliquaryAltar must sit at scene root.");
            SanctuaryShrine altar = altarGo.GetComponent<SanctuaryShrine>();
            Assert.IsNotNull(altar, "Stage2_GothicReliquaryAltar must carry SanctuaryShrine.");
            Assert.AreEqual(3, altar.GemCost);
            Assert.AreEqual(55, altar.GoldCost);
            Assert.IsNotNull(altar.TriggerZone);
            Assert.GreaterOrEqual(altar.TriggerZone.size.x, 3.5f,
                "Stage2_GothicReliquaryAltar runtime trigger width must be widened to >= 3.5u.");

            // Verify Stage 2 LevelExitTrigger is wired and starts uncompleted.
            LevelExitTrigger exitTrigger = UnityEngine.Object.FindAnyObjectByType<LevelExitTrigger>();
            Assert.IsNotNull(exitTrigger, "LevelExitTrigger missing in Main_Level.");
            Assert.IsNotNull(exitTrigger.Session, "LevelExitTrigger must be wired to RunSession.");
            Assert.IsFalse(exitTrigger.Session.IsCompleted, "Stage 2 RunSession must start uncompleted.");

            // Verify BiomeAudioDirector active with Gothic Cathedral music + ambience.
            Assert.IsTrue(BiomeAudioDirector.HasInstance, "BiomeAudioDirector must be active in Main_Level.");
            BiomeAudioDirector director = UnityEngine.Object.FindAnyObjectByType<BiomeAudioDirector>();
            Assert.IsNotNull(director);
            Assert.IsNotNull(director.MusicSource != null ? director.MusicSource.clip : null,
                "Main_Level BiomeAudioDirector must load mus_gothic_cathedral_loop.");
            Assert.IsNotNull(director.AmbienceSource != null ? director.AmbienceSource.clip : null,
                "Main_Level BiomeAudioDirector must load amb_gothic_cathedral_loop.");

            // Simulate non-lethal player hit -> verify RallyPool & HUD HealthBarView RallyFillFraction.
            int hitDamage = Mathf.Max(10, Mathf.Min(30, player.Health.Current - 10));
            bool damaged = player.Health.TakeDamage(new DamageInfo(
                hitDamage,
                -1,
                0f,
                0f,
                isCritical: false,
                source: null,
                isProjectile: false,
                isStomp: false,
                bypassDamageFilter: true,
                bypassInvulnerability: true));
            Assert.IsTrue(damaged, "Non-lethal player hit must apply cleanly.");
            yield return null;

            Assert.IsTrue(player.Health.IsAlive);
            Assert.Greater(player.Health.RallyPool, 0f, "Non-lethal player hit must populate Health.RallyPool.");

            HealthBarView healthBar = UnityEngine.Object.FindAnyObjectByType<HealthBarView>(FindObjectsInactive.Include);
            Assert.IsNotNull(healthBar, "HealthBarView missing in Main_Level HUD.");
            Assert.Greater(healthBar.RallyFillFraction, healthBar.CurrentFillFraction,
                "HealthBarView.RallyFillFraction must exceed CurrentFillFraction while RallyPool is active.");

            // Simulate hit recovery -> verify Health.Current heals from RallyPool.
            int hpBeforeRally = player.Health.Current;
            int recovered = player.Health.RecoverRallyFromHit(25, isCritical: true);
            Assert.Greater(recovered, 0, "RecoverRallyFromHit must heal > 0 HP from active RallyPool.");
            Assert.AreEqual(hpBeforeRally + recovered, player.Health.Current);

            // Test Stage2_GothicReliquaryAltar with 3 Gems -> spends Gems (0) & boosts Max HP.
            PlayModeTestHelper.PositionPlayerAtFeet(player, (Vector2)altar.transform.position);
            yield return new WaitForFixedUpdate();
            yield return null;

            Wallet.Reset();
            Wallet.AddGems(3);
            int maxHpBeforeAltar = player.Health.Max;

            Assert.IsTrue(altar.TryInteract(), "Stage2_GothicReliquaryAltar.TryInteract() must succeed with 3 Gems.");
            Assert.AreEqual(0, Wallet.Gems, "Altar must spend 3 Gems (3 -> 0).");
            Assert.Greater(player.Health.Max, maxHpBeforeAltar, "Altar must permanently boost Player Max HP.");
            Assert.AreEqual(1, altar.UsesCompleted);
        }

        // ==================== Helpers ====================

        private static IEnumerator LoadSceneClean(string sceneName, string scenePath)
        {
            Time.timeScale = 1f;
            AsyncOperation op;
#if UNITY_EDITOR
            op = EditorSceneManager.LoadSceneAsyncInPlayMode(scenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
#endif
            Assert.IsNotNull(op, $"Failed to start async load of '{sceneName}' ({scenePath}).");
            float deadline = Time.realtimeSinceStartup + 10f;
            while (!op.isDone)
            {
                if (Time.realtimeSinceStartup > deadline)
                    Assert.Fail($"Timed out loading scene '{sceneName}'.");
                yield return null;
            }
            yield return null;
        }

        private static IEnumerator WaitForPlayerReady(PlayerController player, float timeoutSeconds)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (player != null && (player.CurrentState == null || player.CurrentState is PlayerSpawnState))
            {
                if (Time.realtimeSinceStartup > deadline)
                    Assert.Fail($"Timed out waiting for PlayerController to leave PlayerSpawnState (state={player.CurrentState?.GetType().Name}).");
                yield return null;
            }
        }

        private static Button FindButtonMatching(params string[] tokens)
        {
            Button[] buttons = UnityEngine.Object.FindObjectsByType<Button>(FindObjectsInactive.Include);
            for (int i = 0; i < buttons.Length; i++)
            {
                Button btn = buttons[i];
                if (btn == null)
                    continue;

                Text label = btn.GetComponentInChildren<Text>(true);
                string text = label != null ? label.text : string.Empty;
                for (int t = 0; t < tokens.Length; t++)
                {
                    string token = tokens[t];
                    if (btn.name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        (!string.IsNullOrEmpty(text) && text.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        return btn;
                    }
                }
            }

            return null;
        }

        private static Slider FindSliderUnderRow(string rowName)
        {
            Slider[] sliders = UnityEngine.Object.FindObjectsByType<Slider>(FindObjectsInactive.Include);
            for (int i = 0; i < sliders.Length; i++)
            {
                Slider s = sliders[i];
                if (s == null)
                    continue;
                Transform cur = s.transform;
                while (cur != null)
                {
                    if (string.Equals(cur.name, rowName, StringComparison.Ordinal))
                        return s;
                    cur = cur.parent;
                }
            }
            return null;
        }
    }
}
