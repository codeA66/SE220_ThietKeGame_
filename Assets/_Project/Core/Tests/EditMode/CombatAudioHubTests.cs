using System.Collections.Generic;
using System.Reflection;
using DeadCells.Core.Audio;
using NUnit.Framework;
using UnityEngine;

namespace DeadCells.Core.Tests
{
    public sealed class CombatAudioHubTests
    {
        private readonly List<AudioClip> _createdClips = new();
        private GameObject _hubGo;

        [SetUp]
        public void SetUp()
        {
            AudioSettingsService.ResetStaticState();
            AudioSettingsService.ResetDefaults(savePrefs: false);
            CombatAudioHub.SetUnscaledClockOverrideForTests(null);
            CombatAudioHub.SetProceduralAmbientEnabled(true);
        }

        [TearDown]
        public void TearDown()
        {
            if (_hubGo != null)
            {
                var hub = _hubGo.GetComponent<CombatAudioHub>();
                if (hub != null)
                {
                    typeof(CombatAudioHub)
                        .GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic)
                        ?.Invoke(hub, null);
                }
                Object.DestroyImmediate(_hubGo);
            }
            _hubGo = null;

            for (int i = _createdClips.Count - 1; i >= 0; i--)
            {
                if (_createdClips[i] != null)
                    Object.DestroyImmediate(_createdClips[i]);
            }
            _createdClips.Clear();

            CombatAudioHub.SetUnscaledClockOverrideForTests(null);
            CombatAudioHub.SetProceduralAmbientEnabled(true);
            AudioSettingsService.ResetStaticState();
            AudioSettingsService.ResetDefaults(savePrefs: false);
        }

        private CombatAudioHub CreateAwakeHub(string name)
        {
            _hubGo = new GameObject(name);
            var hub = _hubGo.AddComponent<CombatAudioHub>();
            typeof(CombatAudioHub)
                .GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(hub, null);
            return hub;
        }

        private AudioClip CreateTestClip(string name, float durationSeconds = 1.0f)
        {
            int samples = Mathf.Max(16, Mathf.RoundToInt(ProceduralSfxLibrary.SampleRate * durationSeconds));
            var clip = AudioClip.Create(name, samples, 1, ProceduralSfxLibrary.SampleRate, false);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
                data[i] = Mathf.Sin(2f * Mathf.PI * 440f * i / ProceduralSfxLibrary.SampleRate) * 0.4f;
            clip.SetData(data, 0);
            _createdClips.Add(clip);
            return clip;
        }

        private static AudioSource GetAmbientSource(CombatAudioHub hub) =>
            (AudioSource)typeof(CombatAudioHub)
                .GetField("_ambientSource", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(hub);

        private static AudioSource[] GetSfxPool(CombatAudioHub hub) =>
            (AudioSource[])typeof(CombatAudioHub)
                .GetField("_sfxPool", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(hub);

        [Test]
        public void SetAmbientMultiplier_ClampsRangeAndUpdatesAmbientSourceVolume()
        {
            var hub = CreateAwakeHub("CombatAudioHub_Test");
            var ambientSource = GetAmbientSource(hub);

            Assert.IsNotNull(ambientSource);
            Assert.AreEqual(1f, CombatAudioHub.AmbientMultiplier, 0.0001f);

            CombatAudioHub.SetAmbientMultiplier(0f);
            Assert.AreEqual(0f, CombatAudioHub.AmbientMultiplier, 0.0001f);
            Assert.AreEqual(0f, ambientSource.volume, 0.0001f);

            CombatAudioHub.SetAmbientMultiplier(2.5f);
            Assert.AreEqual(1f, CombatAudioHub.AmbientMultiplier, 0.0001f);
            Assert.AreEqual(0.18f, ambientSource.volume, 0.0001f);

            CombatAudioHub.SetAmbientMultiplier(-0.5f);
            Assert.AreEqual(0f, CombatAudioHub.AmbientMultiplier, 0.0001f);
            Assert.AreEqual(0f, ambientSource.volume, 0.0001f);
        }

        [Test]
        public void FadeAmbient_DucksAndRestoresOverUnscaledSteps_AndIsNullSafeWithoutInstance()
        {
            Assert.DoesNotThrow(() => CombatAudioHub.SetAmbientMultiplier(0.5f));
            Assert.DoesNotThrow(() => CombatAudioHub.FadeAmbient(0f, 0.5f));
            Assert.AreEqual(1f, CombatAudioHub.AmbientMultiplier, 0.0001f);

            var hub = CreateAwakeHub("CombatAudioHub_FadeTest");
            var ambientSource = GetAmbientSource(hub);

            CombatAudioHub.FadeAmbient(0f, 0.5f);
            hub.TickAmbientFade(0.25f);
            Assert.AreEqual(0.5f, CombatAudioHub.AmbientMultiplier, 0.02f);
            Assert.AreEqual(0.09f, ambientSource.volume, 0.005f);

            hub.TickAmbientFade(0.30f);
            Assert.AreEqual(0f, CombatAudioHub.AmbientMultiplier, 0.0001f);
            Assert.AreEqual(0f, ambientSource.volume, 0.0001f);

            CombatAudioHub.FadeAmbient(1f, 0.6f);
            hub.TickAmbientFade(0.60f);
            Assert.AreEqual(1f, CombatAudioHub.AmbientMultiplier, 0.0001f);
            Assert.AreEqual(0.18f, ambientSource.volume, 0.0001f);

            // OnDestroy after ducking to 0 must reset static AmbientMultiplier back to 1f
            CombatAudioHub.SetAmbientMultiplier(0f);
            Assert.AreEqual(0f, CombatAudioHub.AmbientMultiplier, 0.0001f);
            typeof(CombatAudioHub)
                .GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.Invoke(hub, null);
            Assert.AreEqual(1f, CombatAudioHub.AmbientMultiplier, 0.0001f);
        }

        [Test]
        public void PlayAndPlayClip_EnforceMinRetriggerCooldown40Ms()
        {
            CreateAwakeHub("CombatAudioHub_RetriggerTest");
            CombatAudioHub.SetUnscaledClockOverrideForTests(10.000);

            Assert.IsTrue(CombatAudioHub.TryPlay(SfxId.SwordSlash1), "First trigger must play.");

            CombatAudioHub.SetUnscaledClockOverrideForTests(10.020);
            Assert.IsFalse(CombatAudioHub.TryPlay(SfxId.SwordSlash1), "Retrigger at 20ms (< 40ms) must be suppressed.");

            CombatAudioHub.SetUnscaledClockOverrideForTests(10.039);
            Assert.IsFalse(CombatAudioHub.TryPlay(SfxId.SwordSlash1), "Retrigger at 39ms (< 40ms) must be suppressed.");

            CombatAudioHub.SetUnscaledClockOverrideForTests(10.045);
            Assert.IsTrue(CombatAudioHub.TryPlay(SfxId.SwordSlash1), "Retrigger at 45ms (>= 40ms) must be accepted.");

            AudioClip external = CreateTestClip("ExternalHit", 0.5f);
            CombatAudioHub.SetUnscaledClockOverrideForTests(20.000);
            Assert.IsTrue(CombatAudioHub.PlayClip(external, 0.75f, 0.05f, 0f, AudioPriority.Normal));

            CombatAudioHub.SetUnscaledClockOverrideForTests(20.025);
            Assert.IsFalse(CombatAudioHub.PlayClip(external, 0.75f, 0.05f, 0f, AudioPriority.Normal),
                "External PlayClip within 40ms must also be suppressed.");

            CombatAudioHub.SetUnscaledClockOverrideForTests(20.050);
            Assert.IsTrue(CombatAudioHub.PlayClip(external, 0.75f, 0.05f, 0f, AudioPriority.Normal));
        }

        [Test]
        public void PlayClip_EnforcesMaxEventPolyphonyOf4_NeverExceedingCap()
        {
            var hub = CreateAwakeHub("CombatAudioHub_PolyphonyTest");
            AudioClip clip = CreateTestClip("RapidHit", 1.0f);

            for (int i = 0; i < 6; i++)
            {
                CombatAudioHub.SetUnscaledClockOverrideForTests(10.0 + i * 0.05);
                Assert.IsTrue(CombatAudioHub.PlayClip(clip, 0.8f, 0.05f, 0f, AudioPriority.Normal));
            }

            Assert.AreEqual(CombatAudioHub.MaxEventPolyphony, hub.GetActiveVoiceCountForClip(clip),
                "Active voices for one event must cap strictly at MaxEventPolyphony (4).");

            AudioSource[] pool = GetSfxPool(hub);
            int slotsWithClip = 0;
            for (int i = 0; i < pool.Length; i++)
            {
                if (pool[i].clip == clip)
                    slotsWithClip++;
            }
            Assert.AreEqual(4, slotsWithClip, "Pooled AudioSources assigned to a single event must never exceed 4.");
        }

        [Test]
        public void PriorityVoiceStealing_ProtectsCriticalAndStealsLowestPriorityFirst()
        {
            var hub = CreateAwakeHub("CombatAudioHub_PriorityTest");
            AudioSource[] pool = GetSfxPool(hub);
            CombatAudioHub.SetUnscaledClockOverrideForTests(5.0);

            var lowClips = new AudioClip[4];
            var normalClips = new AudioClip[4];
            for (int i = 0; i < 4; i++)
            {
                lowClips[i] = CreateTestClip($"Low_{i}", 1.0f);
                normalClips[i] = CreateTestClip($"Normal_{i}", 1.0f);
                Assert.IsTrue(CombatAudioHub.PlayClip(lowClips[i], 0.5f, 0f, 0f, AudioPriority.Low));
                Assert.IsTrue(CombatAudioHub.PlayClip(normalClips[i], 0.8f, 0f, 0f, AudioPriority.Normal));
            }

            // Pool is full (4 Low + 4 Normal). A Critical cue must steal a Low voice and keep all 4 Normal voices.
            AudioClip critClip = CreateTestClip("CriticalParry", 1.0f);
            CombatAudioHub.SetUnscaledClockOverrideForTests(5.05);
            Assert.IsTrue(CombatAudioHub.PlayClip(critClip, 1f, 0f, 0f, AudioPriority.Critical));

            int remainingNormal = 0;
            int remainingLow = 0;
            int criticalAssigned = 0;
            for (int i = 0; i < pool.Length; i++)
            {
                if (pool[i].clip == critClip) criticalAssigned++;
                for (int j = 0; j < 4; j++)
                {
                    if (pool[i].clip == normalClips[j]) remainingNormal++;
                    if (pool[i].clip == lowClips[j]) remainingLow++;
                }
            }
            Assert.AreEqual(1, criticalAssigned);
            Assert.AreEqual(4, remainingNormal, "Stealing must target Low priority before touching Normal voices.");
            Assert.AreEqual(3, remainingLow);

            // Fill all 8 slots with Critical voices, then confirm Low & Normal requests are dropped cleanly.
            CombatAudioHub.SetUnscaledClockOverrideForTests(10.0);
            for (int i = 0; i < 8; i++)
            {
                AudioClip c = CreateTestClip($"CritFill_{i}", 1.0f);
                Assert.IsTrue(CombatAudioHub.PlayClip(c, 1f, 0f, 0f, AudioPriority.Critical));
            }

            AudioClip droppedLow = CreateTestClip("DroppedLow", 0.5f);
            AudioClip droppedNormal = CreateTestClip("DroppedNormal", 0.8f);
            CombatAudioHub.SetUnscaledClockOverrideForTests(10.05);
            Assert.IsFalse(CombatAudioHub.PlayClip(droppedLow, 0.5f, 0f, 0f, AudioPriority.Low),
                "Low priority cue must never steal a Critical voice.");
            Assert.IsFalse(CombatAudioHub.PlayClip(droppedNormal, 0.8f, 0f, 0f, AudioPriority.Normal),
                "Normal priority cue must never steal a Critical voice.");
        }

        [Test]
        public void PlayClip_ClampsPanStereoToMaxRange_RespectsMonoDownmix_AndAppliesPitchJitter()
        {
            var hub = CreateAwakeHub("CombatAudioHub_PanPitchTest");
            AudioSource[] pool = GetSfxPool(hub);
            CombatAudioHub.SetUnscaledClockOverrideForTests(1.0);

            AudioClip rightClip = CreateTestClip("PanRight", 0.2f);
            AudioClip leftClip = CreateTestClip("PanLeft", 0.2f);
            AudioClip monoClip = CreateTestClip("PanMono", 0.2f);

            Assert.IsTrue(CombatAudioHub.PlayClip(rightClip, 0.8f, 0.05f, panStereo: 1.5f, priority: AudioPriority.Normal));
            Assert.IsTrue(CombatAudioHub.PlayClip(leftClip, 0.8f, 0.05f, panStereo: -2.0f, priority: AudioPriority.Normal));

            AudioSource rightSrc = FindSourceByClip(pool, rightClip);
            AudioSource leftSrc = FindSourceByClip(pool, leftClip);
            Assert.IsNotNull(rightSrc);
            Assert.IsNotNull(leftSrc);
            Assert.AreEqual(CombatAudioHub.MaxPanStereo, rightSrc.panStereo, 0.0001f);
            Assert.AreEqual(-CombatAudioHub.MaxPanStereo, leftSrc.panStereo, 0.0001f);
            Assert.GreaterOrEqual(rightSrc.pitch, 0.95f - 0.0001f);
            Assert.LessOrEqual(rightSrc.pitch, 1.05f + 0.0001f);

            AudioSettingsService.MonoDownmix = true;
            Assert.IsTrue(CombatAudioHub.PlayClip(monoClip, 0.8f, 0f, panStereo: 0.6f, priority: AudioPriority.Normal));
            AudioSource monoSrc = FindSourceByClip(pool, monoClip);
            Assert.IsNotNull(monoSrc);
            Assert.AreEqual(0f, monoSrc.panStereo, 0.0001f, "MonoDownmix must collapse stereo panning to 0.");
        }

        [Test]
        public void AudioSettingsService_LogarithmicDecibels_PauseDucking_AndPlayerPrefsPersistence()
        {
            // 1. Logarithmic dB math
            Assert.AreEqual(0f, AudioSettingsService.LinearToDecibels(1f), 0.001f);
            Assert.AreEqual(Mathf.Log10(0.5f) * 20f, AudioSettingsService.LinearToDecibels(0.5f), 0.001f);
            Assert.AreEqual(-20f, AudioSettingsService.LinearToDecibels(0.1f), 0.001f);
            Assert.AreEqual(-80f, AudioSettingsService.LinearToDecibels(0f), 0.001f);
            Assert.AreEqual(-80f, AudioSettingsService.LinearToDecibels(0.0001f), 0.001f);
            Assert.AreEqual(0.5f, AudioSettingsService.DecibelsToLinear(AudioSettingsService.LinearToDecibels(0.5f)), 0.001f);

            // 2. Pause ducking affects gameplay & ambience while keeping UI responsive
            var hub = CreateAwakeHub("CombatAudioHub_PauseDuckTest");
            var ambientSource = GetAmbientSource(hub);
            CombatAudioHub.SetUnscaledClockOverrideForTests(3.0);

            AudioSettingsService.SetPauseDucked(true);
            Assert.IsTrue(AudioSettingsService.IsPauseDucked);
            Assert.AreEqual(AudioSettingsService.PauseMusicDuckMultiplier, AudioSettingsService.GetEffectiveLinearGain(AudioBus.Music), 0.0001f);
            Assert.AreEqual(0f, AudioSettingsService.GetEffectiveLinearGain(AudioBus.SfxGameplay), 0.0001f);
            Assert.AreEqual(AudioSettingsService.PauseAmbienceDuckMultiplier, AudioSettingsService.GetEffectiveLinearGain(AudioBus.Ambience), 0.0001f);
            Assert.AreEqual(1f, AudioSettingsService.GetEffectiveLinearGain(AudioBus.SfxUi), 0.0001f);
            if (!AudioSettingsService.HasMixer)
                Assert.AreEqual(0.18f * AudioSettingsService.PauseAmbienceDuckMultiplier, ambientSource.volume, 0.0005f);

            Assert.IsFalse(CombatAudioHub.TryPlay(SfxId.SwordSlash1), "Gameplay SFX must not trigger while pause-ducked.");
            Assert.IsTrue(CombatAudioHub.TryPlay(SfxId.UiConfirm), "UI SFX must remain audible while pause-ducked.");

            AudioSettingsService.SetPauseDucked(false);
            Assert.IsFalse(AudioSettingsService.IsPauseDucked);
            if (!AudioSettingsService.HasMixer)
                Assert.AreEqual(0.18f, ambientSource.volume, 0.0005f);
            CombatAudioHub.SetUnscaledClockOverrideForTests(3.1);
            Assert.IsTrue(CombatAudioHub.TryPlay(SfxId.SwordSlash1), "Gameplay SFX must play again after pause resume.");

            // 3. PlayerPrefs persistence round-trip (restoring pre-existing keys cleanly)
            bool hadMaster = PlayerPrefs.HasKey(AudioSettingsService.PrefKeyMaster);
            float prevMaster = PlayerPrefs.GetFloat(AudioSettingsService.PrefKeyMaster, 1f);
            bool hadMusic = PlayerPrefs.HasKey(AudioSettingsService.PrefKeyMusic);
            float prevMusic = PlayerPrefs.GetFloat(AudioSettingsService.PrefKeyMusic, 1f);
            bool hadMuted = PlayerPrefs.HasKey(AudioSettingsService.PrefKeyMuted);
            int prevMuted = PlayerPrefs.GetInt(AudioSettingsService.PrefKeyMuted, 0);

            try
            {
                AudioSettingsService.SetBusVolume(AudioBus.Master, 0.72f, savePrefs: true);
                AudioSettingsService.SetBusVolume(AudioBus.Music, 0.45f, savePrefs: true);
                AudioSettingsService.SetMuted(true, savePrefs: true);

                AudioSettingsService.ResetStaticState();
                AudioSettingsService.LoadFromPrefs();

                Assert.AreEqual(0.72f, AudioSettingsService.MasterVolume, 0.001f);
                Assert.AreEqual(0.45f, AudioSettingsService.MusicVolume, 0.001f);
                Assert.IsTrue(AudioSettingsService.IsMuted);
                Assert.AreEqual(0f, AudioSettingsService.GetEffectiveLinearGain(AudioBus.Music), 0.0001f);
            }
            finally
            {
                if (hadMaster) PlayerPrefs.SetFloat(AudioSettingsService.PrefKeyMaster, prevMaster);
                else PlayerPrefs.DeleteKey(AudioSettingsService.PrefKeyMaster);

                if (hadMusic) PlayerPrefs.SetFloat(AudioSettingsService.PrefKeyMusic, prevMusic);
                else PlayerPrefs.DeleteKey(AudioSettingsService.PrefKeyMusic);

                if (hadMuted) PlayerPrefs.SetInt(AudioSettingsService.PrefKeyMuted, prevMuted);
                else PlayerPrefs.DeleteKey(AudioSettingsService.PrefKeyMuted);

                PlayerPrefs.Save();
            }
        }

        [Test]
        public void SetProceduralAmbientEnabled_CaptionEvents_AndWebGlUserGestureUnlockWorkCleanly()
        {
            var hub = CreateAwakeHub("CombatAudioHub_AccessibilityTest");
            var ambientSource = GetAmbientSource(hub);

            CombatAudioHub.SetProceduralAmbientEnabled(false);
            Assert.IsFalse(CombatAudioHub.IsProceduralAmbientEnabled);
            Assert.IsFalse(ambientSource.isPlaying);

            AudioCaptionEvent captured = default;
            int captionCount = 0;
            AudioSettingsService.OnAudioCaptionEvent += evt =>
            {
                captured = evt;
                captionCount++;
            };

            CombatAudioHub.SetUnscaledClockOverrideForTests(12.0);
            Assert.IsTrue(CombatAudioHub.TryPlay(SfxId.PlayerHurt, 1f, panStereo: 0.9f));
            Assert.AreEqual(1, captionCount);
            Assert.AreEqual("[Player Hurt]", captured.DisplayText);
            Assert.AreEqual(AudioPriority.Critical, captured.Priority);
            Assert.AreEqual(CombatAudioHub.MaxPanStereo, captured.PanStereo, 0.0001f);

            int unlockCallbacks = 0;
            AudioSettingsService.OnUserGestureUnlocked += () => unlockCallbacks++;
            Assert.IsFalse(AudioSettingsService.HasUserGestureUnlocked);

            AudioSettingsService.NotifyUserGesture();
            AudioSettingsService.NotifyUserGesture();
            Assert.IsTrue(AudioSettingsService.HasUserGestureUnlocked);
            Assert.AreEqual(1, unlockCallbacks, "First user gesture unlock must fire once idempotently.");
        }

        private static AudioSource FindSourceByClip(AudioSource[] pool, AudioClip clip)
        {
            for (int i = 0; i < pool.Length; i++)
            {
                if (pool[i] != null && pool[i].clip == clip)
                    return pool[i];
            }
            return null;
        }
    }
}
