using System;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace DeadCells.Core.Audio
{
    /// <summary>
    /// Scene-aware biome music and ambience director for Bellwell non-BossDeath scenes
    /// (<c>MainMenu</c>, <c>NhaGiamGiengChuong</c>, <c>Main_Level</c>).
    /// Strictly no-ops on <c>DeathArena</c> so BossDeath's DSP-scheduled encounter music
    /// and ambience remain completely untouched.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BiomeAudioDirector : MonoBehaviour
    {
        public const string MainMenuMusicResourcePath = "Music/mus_mainmenu_bellwell_loop";
        public const string PrisonMusicResourcePath = "Music/mus_prison_explore_loop";
        public const string CathedralMusicResourcePath = "Music/mus_gothic_cathedral_loop";
        public const string CathedralAmbienceResourcePath = "Music/amb_gothic_cathedral_loop";

        public const float MainMenuMusicGain = 0.42f;
        public const float PrisonMusicGain = 0.38f;
        public const float CathedralMusicGain = 0.40f;
        public const float CathedralAmbienceGain = 0.32f;

        private const float DefaultFadeSeconds = 1.2f;
        private const float SanctuaryDuckFadeSeconds = 0.5f;
        private const float AmbientMultiplierSanctuaryThreshold = 0.05f;

        private static BiomeAudioDirector _instance;
        private static bool s_sceneHookRegistered;

        private AudioSource _musicSource;
        private AudioSource _ambienceSource;

        private string _activeSceneName = string.Empty;
        private float _musicNominalGain;
        private float _musicCurrentGain;
        private float _musicTargetGain;
        private float _musicFadeRate;

        private float _ambienceCurrentGain;
        private float _ambienceTargetGain;
        private float _ambienceFadeRate;

        private bool _suppressedProceduralAmbient;
        private bool _settingsSubscribed;
        private bool _sanctuaryDucked;

        public static bool HasInstance => _instance != null;
        public AudioSource MusicSource => _musicSource;
        public AudioSource AmbienceSource => _ambienceSource;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            if (s_sceneHookRegistered)
            {
                SceneManager.sceneLoaded -= OnSceneLoaded;
                s_sceneHookRegistered = false;
            }

            _instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterSceneHook()
        {
            if (s_sceneHookRegistered)
                return;

            s_sceneHookRegistered = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void BootstrapActiveScene()
        {
            if (!Application.isPlaying)
                return;

            HandleSceneActivated(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!Application.isPlaying || mode == LoadSceneMode.Additive)
                return;

            HandleSceneActivated(scene);
        }

        public static bool IsDeathArenaScene(string sceneName)
        {
            return !string.IsNullOrEmpty(sceneName) &&
                   sceneName.IndexOf("DeathArena", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static string ResolveMusicResourcePathForScene(string sceneName)
        {
            if (string.IsNullOrWhiteSpace(sceneName) || IsDeathArenaScene(sceneName))
                return null;

            string trimmed = sceneName.Trim();
            if (string.Equals(trimmed, "MainMenu", StringComparison.OrdinalIgnoreCase))
                return MainMenuMusicResourcePath;
            if (string.Equals(trimmed, "NhaGiamGiengChuong", StringComparison.OrdinalIgnoreCase))
                return PrisonMusicResourcePath;
            if (string.Equals(trimmed, "Main_Level", StringComparison.OrdinalIgnoreCase))
                return CathedralMusicResourcePath;

            return null;
        }

        public static string ResolveAmbienceResourcePathForScene(string sceneName)
        {
            if (string.IsNullOrWhiteSpace(sceneName) || IsDeathArenaScene(sceneName))
                return null;

            string trimmed = sceneName.Trim();
            if (string.Equals(trimmed, "Main_Level", StringComparison.OrdinalIgnoreCase))
                return CathedralAmbienceResourcePath;

            return null;
        }

        public static float ResolveMusicGainForScene(string sceneName)
        {
            if (string.IsNullOrWhiteSpace(sceneName) || IsDeathArenaScene(sceneName))
                return 0f;

            string trimmed = sceneName.Trim();
            if (string.Equals(trimmed, "MainMenu", StringComparison.OrdinalIgnoreCase))
                return MainMenuMusicGain;
            if (string.Equals(trimmed, "NhaGiamGiengChuong", StringComparison.OrdinalIgnoreCase))
                return PrisonMusicGain;
            if (string.Equals(trimmed, "Main_Level", StringComparison.OrdinalIgnoreCase))
                return CathedralMusicGain;

            return 0f;
        }

        public static float ResolveAmbienceGainForScene(string sceneName)
        {
            if (string.IsNullOrWhiteSpace(sceneName) || IsDeathArenaScene(sceneName))
                return 0f;

            string trimmed = sceneName.Trim();
            if (string.Equals(trimmed, "Main_Level", StringComparison.OrdinalIgnoreCase))
                return CathedralAmbienceGain;

            return 0f;
        }

        private static void HandleSceneActivated(Scene scene)
        {
            if (!Application.isPlaying)
                return;

            string sceneName = scene.name ?? string.Empty;

            // STRICT DEATHARENA NO-OP: stop/fade cleanly and never touch BossDeath audio or procedural ambient flag.
            if (IsDeathArenaScene(sceneName))
            {
                if (_instance != null)
                    _instance.StopForDeathArenaNoOp();
                return;
            }

            string musicPath = ResolveMusicResourcePathForScene(sceneName);
            string ambPath = ResolveAmbienceResourcePathForScene(sceneName);
            if (string.IsNullOrEmpty(musicPath) && string.IsNullOrEmpty(ambPath))
            {
                if (_instance != null)
                    _instance.StopAndRestoreProceduralAmbient();
                return;
            }

            if (FindAnyObjectByType<AudioListener>() == null)
                return;

            if (_instance == null)
            {
                BiomeAudioDirector existing = FindAnyObjectByType<BiomeAudioDirector>();
                if (existing != null)
                {
                    _instance = existing;
                }
                else
                {
                    var go = new GameObject("BiomeAudioDirector");
                    _instance = go.AddComponent<BiomeAudioDirector>();
                }
            }

            _instance.ApplySceneAudio(sceneName);
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            AudioSettingsService.EnsureInitialized();
            EnsureAudioSources();
            SubscribeSettings();
        }

        private void OnDestroy()
        {
            UnsubscribeSettings();

            if (_suppressedProceduralAmbient)
            {
                _suppressedProceduralAmbient = false;
                CombatAudioHub.SetProceduralAmbientEnabled(true);
            }

            if (_instance == this)
                _instance = null;
        }

        private void Update()
        {
            if (!Application.isPlaying)
                return;

            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.1f);
            if (dt <= 0f)
                return;

            if (string.Equals(_activeSceneName, "NhaGiamGiengChuong", StringComparison.OrdinalIgnoreCase))
            {
                bool sanctuaryActive = !CombatAudioHub.IsProceduralAmbientEnabled ||
                                       CombatAudioHub.AmbientMultiplier < AmbientMultiplierSanctuaryThreshold;
                if (sanctuaryActive != _sanctuaryDucked)
                {
                    _sanctuaryDucked = sanctuaryActive;
                    float target = sanctuaryActive ? 0f : _musicNominalGain;
                    BeginMusicFade(target, SanctuaryDuckFadeSeconds);
                }
            }

            bool dirty = false;

            if (!Mathf.Approximately(_musicCurrentGain, _musicTargetGain))
            {
                _musicCurrentGain = Mathf.MoveTowards(_musicCurrentGain, _musicTargetGain, _musicFadeRate * dt);
                dirty = true;
            }

            if (!Mathf.Approximately(_ambienceCurrentGain, _ambienceTargetGain))
            {
                _ambienceCurrentGain = Mathf.MoveTowards(_ambienceCurrentGain, _ambienceTargetGain, _ambienceFadeRate * dt);
                dirty = true;
            }

            if (dirty)
                ApplyEffectiveVolumes();
        }

        private void EnsureAudioSources()
        {
            if (_musicSource == null)
            {
                var musicGo = new GameObject("BiomeMusicSource");
                musicGo.transform.SetParent(transform, false);
                _musicSource = musicGo.AddComponent<AudioSource>();
                _musicSource.playOnAwake = false;
                _musicSource.loop = true;
                _musicSource.spatialBlend = 0f;
                _musicSource.volume = 0f;
                _musicSource.outputAudioMixerGroup = AudioSettingsService.GetGroup(AudioBus.Music);
            }

            if (_ambienceSource == null)
            {
                var ambGo = new GameObject("BiomeAmbienceSource");
                ambGo.transform.SetParent(transform, false);
                _ambienceSource = ambGo.AddComponent<AudioSource>();
                _ambienceSource.playOnAwake = false;
                _ambienceSource.loop = true;
                _ambienceSource.spatialBlend = 0f;
                _ambienceSource.volume = 0f;
                _ambienceSource.outputAudioMixerGroup = AudioSettingsService.GetGroup(AudioBus.Ambience);
            }
        }

        private void ApplySceneAudio(string sceneName)
        {
            if (IsDeathArenaScene(sceneName))
            {
                StopForDeathArenaNoOp();
                return;
            }

            EnsureAudioSources();
            _activeSceneName = sceneName ?? string.Empty;
            _sanctuaryDucked = false;

            string musicPath = ResolveMusicResourcePathForScene(_activeSceneName);
            string ambPath = ResolveAmbienceResourcePathForScene(_activeSceneName);
            float targetMusicGain = ResolveMusicGainForScene(_activeSceneName);
            float targetAmbGain = ResolveAmbienceGainForScene(_activeSceneName);
            float fadeDuration = DefaultFadeSeconds;

            // Configure Music Source
            AudioClip musicClip = string.IsNullOrEmpty(musicPath) ? null : Resources.Load<AudioClip>(musicPath);
            _musicNominalGain = musicClip != null ? targetMusicGain : 0f;
            if (musicClip != null)
            {
                if (_musicSource.clip != musicClip)
                {
                    _musicSource.Stop();
                    _musicSource.clip = musicClip;
                    _musicCurrentGain = 0f;
                }

                _musicSource.outputAudioMixerGroup = AudioSettingsService.GetGroup(AudioBus.Music);
                if (Application.isPlaying && !_musicSource.isPlaying)
                    _musicSource.Play();

                bool sanctuaryActive = string.Equals(_activeSceneName, "NhaGiamGiengChuong", StringComparison.OrdinalIgnoreCase) &&
                                       (!CombatAudioHub.IsProceduralAmbientEnabled || CombatAudioHub.AmbientMultiplier < AmbientMultiplierSanctuaryThreshold);
                _sanctuaryDucked = sanctuaryActive;
                BeginMusicFade(sanctuaryActive ? 0f : _musicNominalGain, fadeDuration);
            }
            else
            {
                _musicCurrentGain = 0f;
                _musicTargetGain = 0f;
                _musicFadeRate = 1f;
                if (_musicSource.isPlaying)
                    _musicSource.Stop();
                _musicSource.clip = null;
            }

            // Configure Ambience Source (Main_Level replaces CombatAudioHub procedural dungeon drone cleanly)
            AudioClip ambClip = string.IsNullOrEmpty(ambPath) ? null : Resources.Load<AudioClip>(ambPath);
            if (ambClip != null)
            {
                if (_ambienceSource.clip != ambClip)
                {
                    _ambienceSource.Stop();
                    _ambienceSource.clip = ambClip;
                    _ambienceCurrentGain = 0f;
                }

                _ambienceSource.outputAudioMixerGroup = AudioSettingsService.GetGroup(AudioBus.Ambience);
                if (Application.isPlaying && !_ambienceSource.isPlaying)
                    _ambienceSource.Play();

                CombatAudioHub.SetProceduralAmbientEnabled(false);
                _suppressedProceduralAmbient = true;
                BeginAmbienceFade(targetAmbGain, fadeDuration);
            }
            else
            {
                _ambienceCurrentGain = 0f;
                _ambienceTargetGain = 0f;
                _ambienceFadeRate = 1f;
                if (_ambienceSource.isPlaying)
                    _ambienceSource.Stop();
                _ambienceSource.clip = null;

                if (_suppressedProceduralAmbient)
                {
                    _suppressedProceduralAmbient = false;
                    CombatAudioHub.SetProceduralAmbientEnabled(true);
                }
            }

            ApplyEffectiveVolumes();
        }

        private void StopForDeathArenaNoOp()
        {
            _activeSceneName = string.Empty;
            _musicNominalGain = 0f;
            _musicCurrentGain = 0f;
            _musicTargetGain = 0f;
            _ambienceCurrentGain = 0f;
            _ambienceTargetGain = 0f;
            _sanctuaryDucked = false;
            // Clear suppression tracking WITHOUT calling CombatAudioHub.SetProceduralAmbientEnabled on DeathArena.
            _suppressedProceduralAmbient = false;

            if (_musicSource != null)
            {
                _musicSource.volume = 0f;
                if (_musicSource.isPlaying)
                    _musicSource.Stop();
                _musicSource.clip = null;
            }

            if (_ambienceSource != null)
            {
                _ambienceSource.volume = 0f;
                if (_ambienceSource.isPlaying)
                    _ambienceSource.Stop();
                _ambienceSource.clip = null;
            }
        }

        private void StopAndRestoreProceduralAmbient()
        {
            bool restoreProcedural = _suppressedProceduralAmbient;
            StopForDeathArenaNoOp();
            if (restoreProcedural)
                CombatAudioHub.SetProceduralAmbientEnabled(true);
        }

        private void BeginMusicFade(float targetGain, float durationSeconds)
        {
            _musicTargetGain = Mathf.Clamp01(targetGain);
            if (durationSeconds <= 0.001f)
            {
                _musicCurrentGain = _musicTargetGain;
                _musicFadeRate = 1f;
                ApplyEffectiveVolumes();
                return;
            }

            float distance = Mathf.Abs(_musicTargetGain - _musicCurrentGain);
            _musicFadeRate = Mathf.Max(0.01f, Mathf.Max(distance, 0.25f) / durationSeconds);
        }

        private void BeginAmbienceFade(float targetGain, float durationSeconds)
        {
            _ambienceTargetGain = Mathf.Clamp01(targetGain);
            if (durationSeconds <= 0.001f)
            {
                _ambienceCurrentGain = _ambienceTargetGain;
                _ambienceFadeRate = 1f;
                ApplyEffectiveVolumes();
                return;
            }

            float distance = Mathf.Abs(_ambienceTargetGain - _ambienceCurrentGain);
            _ambienceFadeRate = Mathf.Max(0.01f, Mathf.Max(distance, 0.25f) / durationSeconds);
        }

        private void SubscribeSettings()
        {
            if (_settingsSubscribed)
                return;

            _settingsSubscribed = true;
            AudioSettingsService.OnSettingsChanged += HandleSettingsChanged;
            AudioSettingsService.OnUserGestureUnlocked += HandleUserGestureUnlocked;
        }

        private void UnsubscribeSettings()
        {
            if (!_settingsSubscribed)
                return;

            _settingsSubscribed = false;
            AudioSettingsService.OnSettingsChanged -= HandleSettingsChanged;
            AudioSettingsService.OnUserGestureUnlocked -= HandleUserGestureUnlocked;
        }

        private void HandleSettingsChanged()
        {
            ApplyEffectiveVolumes();
        }

        private void HandleUserGestureUnlocked()
        {
            if (!Application.isPlaying || IsDeathArenaScene(_activeSceneName))
                return;

            if (_musicSource != null && _musicSource.clip != null && !_musicSource.isPlaying && _musicNominalGain > 0.001f)
                _musicSource.Play();

            if (_ambienceSource != null && _ambienceSource.clip != null && !_ambienceSource.isPlaying && _ambienceTargetGain > 0.001f)
                _ambienceSource.Play();

            ApplyEffectiveVolumes();
        }

        private void ApplyEffectiveVolumes()
        {
            if (_musicSource != null)
            {
                if (_musicSource.outputAudioMixerGroup == null)
                    _musicSource.outputAudioMixerGroup = AudioSettingsService.GetGroup(AudioBus.Music);

                float fallback = AudioSettingsService.GetFallbackSourceMultiplier(AudioBus.Music, _musicSource);
                _musicSource.volume = Mathf.Clamp01(_musicCurrentGain * fallback);
            }

            if (_ambienceSource != null)
            {
                if (_ambienceSource.outputAudioMixerGroup == null)
                    _ambienceSource.outputAudioMixerGroup = AudioSettingsService.GetGroup(AudioBus.Ambience);

                float fallback = AudioSettingsService.GetFallbackSourceMultiplier(AudioBus.Ambience, _ambienceSource);
                _ambienceSource.volume = Mathf.Clamp01(_ambienceCurrentGain * fallback);
            }
        }
    }
}
