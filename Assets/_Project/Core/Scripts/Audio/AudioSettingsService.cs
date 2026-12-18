using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace DeadCells.Core
{
    /// <summary>
    /// Unified reference-counted menu pause authority shared across Core, CameraSystem, Combat,
    /// Player, HUD, NhaGiamGiengChuong, and BossDeath without introducing cross-feature assembly cycles.
    /// </summary>
    public static class MenuPauseState
    {
        private static int s_leaseCount;
        private static bool s_sceneHookRegistered;

        public static int LeaseCount => s_leaseCount;
        public static bool IsPaused => s_leaseCount > 0;

        public static void Acquire()
        {
            s_leaseCount++;
        }

        public static void Release()
        {
            if (s_leaseCount > 0)
                s_leaseCount--;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterSceneResetHook()
        {
            if (s_sceneHookRegistered)
                return;
            s_sceneHookRegistered = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single)
                ResetOnSingleSceneLoad();
        }

        public static void ResetOnSingleSceneLoad()
        {
            if (s_leaseCount > 0 || Audio.AudioSettingsService.IsPauseDucked)
            {
                s_leaseCount = 0;
                Audio.AudioSettingsService.SetPauseDucked(false);
                if (Time.timeScale == 0f)
                    Time.timeScale = 1f;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetForDomainReload()
        {
            s_leaseCount = 0;
            if (s_sceneHookRegistered)
            {
                SceneManager.sceneLoaded -= OnSceneLoaded;
                s_sceneHookRegistered = false;
            }
        }
    }
}

namespace DeadCells.Core.Audio
{
    public enum AudioBus
    {
        Master = 0,
        Music = 1,
        SfxGameplay = 2,
        SfxUi = 3,
        Vo = 4,
        Ambience = 5
    }

    public enum AudioPriority
    {
        Low = 0,
        Normal = 1,
        High = 2,
        Critical = 3
    }

    public readonly struct AudioCaptionEvent
    {
        public readonly string EventKey;
        public readonly string DisplayText;
        public readonly AudioBus Bus;
        public readonly AudioPriority Priority;
        public readonly float PanStereo;
        public readonly float UnscaledTime;

        public AudioCaptionEvent(
            string eventKey,
            string displayText,
            AudioBus bus,
            AudioPriority priority,
            float panStereo,
            float unscaledTime)
        {
            EventKey = eventKey ?? string.Empty;
            DisplayText = displayText ?? string.Empty;
            Bus = bus;
            Priority = priority;
            PanStereo = Mathf.Clamp(panStereo, -1f, 1f);
            UnscaledTime = unscaledTime;
        }
    }

    /// <summary>
    /// Central audio settings, logarithmic dB mixer binding, PlayerPrefs persistence,
    /// pause-menu bus ducking, WebGL user-gesture resume, and closed-caption event bus.
    /// Null-safe in EditMode when MasterAudioMixer is not loaded.
    /// </summary>
    public static class AudioSettingsService
    {
        public const string MixerResourceName = "MasterAudioMixer";

        public const string GroupMaster = "Master";
        public const string GroupMusic = "Music";
        public const string GroupSfxGameplay = "SFX_Gameplay";
        public const string GroupSfxUi = "SFX_UI";
        public const string GroupVo = "VO";
        public const string GroupAmbience = "Ambience";

        public const string ParamMasterVol = "MasterVol";
        public const string ParamMusicVol = "MusicVol";
        public const string ParamSfxVol = "SfxVol";
        public const string ParamUiVol = "UiVol";
        public const string ParamVoVol = "VoVol";
        public const string ParamAmbienceVol = "AmbienceVol";

        public const string PrefKeyMaster = "Audio.MasterVolume";
        public const string PrefKeyMusic = "Audio.MusicVolume";
        public const string PrefKeySfx = "Audio.SfxVolume";
        public const string PrefKeyUi = "Audio.UiVolume";
        public const string PrefKeyVo = "Audio.VoVolume";
        public const string PrefKeyAmbience = "Audio.AmbienceVolume";
        public const string PrefKeyMuted = "Audio.Muted";
        public const string PrefKeyCaptions = "Audio.CaptionsEnabled";
        public const string PrefKeyMono = "Audio.MonoDownmix";

        public const float MinLinearVolume = 0.0001f;
        public const float MutedDecibels = -80f;

        public const float PauseMusicDuckMultiplier = 0.25f;
        public const float PauseSfxDuckMultiplier = 0f;
        public const float PauseAmbienceDuckMultiplier = 0.20f;
        public const float PauseVoDuckMultiplier = 0.25f;
        public const float PauseUiDuckMultiplier = 1f;
        public const float VoMusicDuckDecibels = -4f;
        public const float VoAmbienceDuckDecibels = -3f;
        public const float DefaultHdrMusicDuckDecibels = -2.0f;
        public const float DefaultHdrMusicDuckHoldSeconds = 0.18f;
        public const float DefaultHdrMusicDuckReleaseSeconds = 0.14f;

        private static readonly Dictionary<AudioBus, AudioMixerGroup> s_groupCache = new();
        private static AudioMixer s_mixer;
        private static bool s_mixerLoaded;
        private static bool s_prefsLoaded;

        private static float s_masterVolume = 1f;
        private static float s_musicVolume = 1f;
        private static float s_sfxVolume = 1f;
        private static float s_uiVolume = 1f;
        private static float s_voVolume = 1f;
        private static float s_ambienceVolume = 1f;
        private static bool s_isMuted;
        private static bool s_isPauseDucked;
        private static float s_voDuckNormalized;
        private static float s_hdrMusicDuckDb;
        private static float s_hdrHoldRemaining;
        private static float s_hdrReleaseRemaining;
        private static float s_hdrReleaseStartDb;
        private static bool s_captionsEnabled;
        private static bool s_monoDownmix;
        private static bool s_userGestureUnlocked;

        public static event Action OnSettingsChanged;
        public static event Action<AudioCaptionEvent> OnAudioCaptionEvent;
        public static event Action OnUserGestureUnlocked;

        public static float MasterVolume
        {
            get { EnsureInitialized(); return s_masterVolume; }
            set => SetBusVolume(AudioBus.Master, value);
        }

        public static float MusicVolume
        {
            get { EnsureInitialized(); return s_musicVolume; }
            set => SetBusVolume(AudioBus.Music, value);
        }

        public static float SfxVolume
        {
            get { EnsureInitialized(); return s_sfxVolume; }
            set => SetBusVolume(AudioBus.SfxGameplay, value);
        }

        public static float UiVolume
        {
            get { EnsureInitialized(); return s_uiVolume; }
            set => SetBusVolume(AudioBus.SfxUi, value);
        }

        public static float VoVolume
        {
            get { EnsureInitialized(); return s_voVolume; }
            set => SetBusVolume(AudioBus.Vo, value);
        }

        public static float AmbienceVolume
        {
            get { EnsureInitialized(); return s_ambienceVolume; }
            set => SetBusVolume(AudioBus.Ambience, value);
        }

        public static bool IsMuted
        {
            get { EnsureInitialized(); return s_isMuted; }
            set => SetMuted(value);
        }

        public static bool IsPauseDucked => s_isPauseDucked;
        public static float VoDuckNormalized => s_voDuckNormalized;
        public static float HdrMusicDuckDecibels => s_hdrMusicDuckDb;

        public static bool CaptionsEnabled
        {
            get { EnsureInitialized(); return s_captionsEnabled; }
            set
            {
                EnsureInitialized();
                if (s_captionsEnabled == value)
                    return;
                s_captionsEnabled = value;
                PlayerPrefs.SetInt(PrefKeyCaptions, value ? 1 : 0);
                OnSettingsChanged?.Invoke();
            }
        }

        public static bool MonoDownmix
        {
            get { EnsureInitialized(); return s_monoDownmix; }
            set
            {
                EnsureInitialized();
                if (s_monoDownmix == value)
                    return;
                s_monoDownmix = value;
                PlayerPrefs.SetInt(PrefKeyMono, value ? 1 : 0);
                OnSettingsChanged?.Invoke();
            }
        }

        public static bool HasUserGestureUnlocked => s_userGestureUnlocked;

        public static AudioMixer Mixer
        {
            get
            {
                if (!s_mixerLoaded)
                {
                    s_mixerLoaded = true;
                    s_mixer = Resources.Load<AudioMixer>(MixerResourceName);
                }
                return s_mixer;
            }
        }

        public static bool HasMixer => Mixer != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetStaticState()
        {
            s_groupCache.Clear();
            s_mixer = null;
            s_mixerLoaded = false;
            s_prefsLoaded = false;
            s_masterVolume = 1f;
            s_musicVolume = 1f;
            s_sfxVolume = 1f;
            s_uiVolume = 1f;
            s_voVolume = 1f;
            s_ambienceVolume = 1f;
            s_isMuted = false;
            s_isPauseDucked = false;
            s_voDuckNormalized = 0f;
            s_hdrMusicDuckDb = 0f;
            s_hdrHoldRemaining = 0f;
            s_hdrReleaseRemaining = 0f;
            s_hdrReleaseStartDb = 0f;
            s_captionsEnabled = false;
            s_monoDownmix = false;
            s_userGestureUnlocked = false;
            OnSettingsChanged = null;
            OnAudioCaptionEvent = null;
            OnUserGestureUnlocked = null;
        }

        /// <summary>
        /// Converts a linear [0, 1] slider value to logarithmic decibels using
        /// Mathf.Log10(Mathf.Clamp(v, 0.0001f, 1f)) * 20f.
        /// </summary>
        public static float LinearToDecibels(float linear)
        {
            if (float.IsNaN(linear) || linear <= MinLinearVolume)
                return MutedDecibels;
            float clamped = Mathf.Clamp(linear, MinLinearVolume, 1f);
            return Mathf.Log10(clamped) * 20f;
        }

        public static float DecibelsToLinear(float decibels)
        {
            if (float.IsNaN(decibels) || decibels <= MutedDecibels)
                return 0f;
            return Mathf.Clamp01(Mathf.Pow(10f, decibels / 20f));
        }

        public static void EnsureInitialized()
        {
            if (s_prefsLoaded)
                return;
            LoadFromPrefs();
        }

        public static void LoadFromPrefs()
        {
            s_prefsLoaded = true;
            s_masterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefKeyMaster, 1f));
            s_musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefKeyMusic, 1f));
            s_sfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefKeySfx, 1f));
            s_uiVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefKeyUi, 1f));
            s_voVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefKeyVo, 1f));
            s_ambienceVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefKeyAmbience, 1f));
            s_isMuted = PlayerPrefs.GetInt(PrefKeyMuted, 0) != 0;
            s_captionsEnabled = PlayerPrefs.GetInt(PrefKeyCaptions, 0) != 0;
            s_monoDownmix = PlayerPrefs.GetInt(PrefKeyMono, 0) != 0;
            ApplyAllToMixer();
        }

        public static void ResetDefaults(bool savePrefs = false)
        {
            s_prefsLoaded = true;
            s_masterVolume = 1f;
            s_musicVolume = 1f;
            s_sfxVolume = 1f;
            s_uiVolume = 1f;
            s_voVolume = 1f;
            s_ambienceVolume = 1f;
            s_isMuted = false;
            s_isPauseDucked = false;
            s_voDuckNormalized = 0f;
            s_hdrMusicDuckDb = 0f;
            s_hdrHoldRemaining = 0f;
            s_hdrReleaseRemaining = 0f;
            s_hdrReleaseStartDb = 0f;
            s_captionsEnabled = false;
            s_monoDownmix = false;

            if (savePrefs)
            {
                PlayerPrefs.SetFloat(PrefKeyMaster, s_masterVolume);
                PlayerPrefs.SetFloat(PrefKeyMusic, s_musicVolume);
                PlayerPrefs.SetFloat(PrefKeySfx, s_sfxVolume);
                PlayerPrefs.SetFloat(PrefKeyUi, s_uiVolume);
                PlayerPrefs.SetFloat(PrefKeyVo, s_voVolume);
                PlayerPrefs.SetFloat(PrefKeyAmbience, s_ambienceVolume);
                PlayerPrefs.SetInt(PrefKeyMuted, 0);
                PlayerPrefs.SetInt(PrefKeyCaptions, 0);
                PlayerPrefs.SetInt(PrefKeyMono, 0);
                PlayerPrefs.Save();
            }

            ApplyAllToMixer();
            OnSettingsChanged?.Invoke();
        }

        public static float GetBusVolume(AudioBus bus)
        {
            EnsureInitialized();
            return bus switch
            {
                AudioBus.Master => s_masterVolume,
                AudioBus.Music => s_musicVolume,
                AudioBus.SfxGameplay => s_sfxVolume,
                AudioBus.SfxUi => s_uiVolume,
                AudioBus.Vo => s_voVolume,
                AudioBus.Ambience => s_ambienceVolume,
                _ => 1f
            };
        }

        public static void SetBusVolume(AudioBus bus, float linear, bool savePrefs = true)
        {
            EnsureInitialized();
            float clamped = float.IsNaN(linear) ? 0f : Mathf.Clamp01(linear);
            switch (bus)
            {
                case AudioBus.Master:
                    s_masterVolume = clamped;
                    if (savePrefs) PlayerPrefs.SetFloat(PrefKeyMaster, clamped);
                    break;
                case AudioBus.Music:
                    s_musicVolume = clamped;
                    if (savePrefs) PlayerPrefs.SetFloat(PrefKeyMusic, clamped);
                    break;
                case AudioBus.SfxGameplay:
                    s_sfxVolume = clamped;
                    if (savePrefs) PlayerPrefs.SetFloat(PrefKeySfx, clamped);
                    break;
                case AudioBus.SfxUi:
                    s_uiVolume = clamped;
                    if (savePrefs) PlayerPrefs.SetFloat(PrefKeyUi, clamped);
                    break;
                case AudioBus.Vo:
                    s_voVolume = clamped;
                    if (savePrefs) PlayerPrefs.SetFloat(PrefKeyVo, clamped);
                    break;
                case AudioBus.Ambience:
                    s_ambienceVolume = clamped;
                    if (savePrefs) PlayerPrefs.SetFloat(PrefKeyAmbience, clamped);
                    break;
            }

            if (savePrefs)
                PlayerPrefs.Save();

            ApplyAllToMixer();
            OnSettingsChanged?.Invoke();
        }

        public static void SetMuted(bool muted, bool savePrefs = true)
        {
            EnsureInitialized();
            s_isMuted = muted;
            if (savePrefs)
            {
                PlayerPrefs.SetInt(PrefKeyMuted, muted ? 1 : 0);
                PlayerPrefs.Save();
            }

            ApplyAllToMixer();
            OnSettingsChanged?.Invoke();
        }

        public static void ToggleMuted(bool savePrefs = true) => SetMuted(!IsMuted, savePrefs);

        /// <summary>
        /// Applies or clears pause-menu bus attenuation across both MasterAudioMixer
        /// (when loaded) and fallback AudioSource volume multipliers (EditMode / unmixed).
        /// </summary>
        public static void SetPauseDucked(bool paused)
        {
            EnsureInitialized();
            if (s_isPauseDucked == paused)
                return;

            s_isPauseDucked = paused;
            ApplyAllToMixer();
            OnSettingsChanged?.Invoke();
        }

        public static float GetPauseDuckMultiplier(AudioBus bus)
        {
            if (!s_isPauseDucked)
                return 1f;

            return bus switch
            {
                AudioBus.Music => PauseMusicDuckMultiplier,
                AudioBus.SfxGameplay => PauseSfxDuckMultiplier,
                AudioBus.Ambience => PauseAmbienceDuckMultiplier,
                AudioBus.Vo => PauseVoDuckMultiplier,
                AudioBus.SfxUi => PauseUiDuckMultiplier,
                _ => 1f
            };
        }

        /// <summary>
        /// Applies or clears runtime VO sidechain ducking [0..1] onto Music (-4 dB) and Ambience (-3 dB).
        /// </summary>
        public static void SetVoDuckNormalized(float normalized)
        {
            EnsureInitialized();
            float clamped = float.IsNaN(normalized) ? 0f : Mathf.Clamp01(normalized);
            if (Mathf.Approximately(s_voDuckNormalized, clamped))
                return;

            s_voDuckNormalized = clamped;
            ApplyAllToMixer();
            OnSettingsChanged?.Invoke();
        }

        public static float GetVoDuckMultiplier(AudioBus bus)
        {
            if (s_voDuckNormalized <= 0f)
                return 1f;

            return bus switch
            {
                AudioBus.Music => Mathf.Lerp(1f, DecibelsToLinear(VoMusicDuckDecibels), s_voDuckNormalized),
                AudioBus.Ambience => Mathf.Lerp(1f, DecibelsToLinear(VoAmbienceDuckDecibels), s_voDuckNormalized),
                _ => 1f
            };
        }

        /// <summary>
        /// WebGL-safe DICE HDR micro-ducking on the Music bus via Mixer SetFloat + fallback linear gain.
        /// Composes multiplicatively with Pause and VO ducking; deeper overlapping ducks win and extend hold.
        /// </summary>
        public static void TriggerHdrMusicDuck(
            float duckDb = DefaultHdrMusicDuckDecibels,
            float holdSeconds = DefaultHdrMusicDuckHoldSeconds)
        {
            EnsureInitialized();
            if (float.IsNaN(duckDb) || float.IsNaN(holdSeconds) || holdSeconds <= 0f)
                return;

            float clampedDb = Mathf.Clamp(duckDb, -12f, 0f);
            if (clampedDb >= -0.001f)
                return;

            float nextDb = Mathf.Min(s_hdrMusicDuckDb, clampedDb);
            bool changed = !Mathf.Approximately(s_hdrMusicDuckDb, nextDb);
            s_hdrMusicDuckDb = nextDb;
            s_hdrHoldRemaining = Mathf.Max(s_hdrHoldRemaining, holdSeconds);
            s_hdrReleaseRemaining = 0f;
            s_hdrReleaseStartDb = 0f;

            if (changed)
            {
                ApplyAllToMixer();
                OnSettingsChanged?.Invoke();
            }
        }

        public static void ClearHdrDuckImmediate()
        {
            if (s_hdrMusicDuckDb == 0f && s_hdrHoldRemaining <= 0f && s_hdrReleaseRemaining <= 0f)
                return;

            s_hdrMusicDuckDb = 0f;
            s_hdrHoldRemaining = 0f;
            s_hdrReleaseRemaining = 0f;
            s_hdrReleaseStartDb = 0f;
            ApplyAllToMixer();
            OnSettingsChanged?.Invoke();
        }

        public static void TickHdrDuck(float unscaledDt)
        {
            if (s_isPauseDucked || MenuPauseState.IsPaused)
                return;
            if (float.IsNaN(unscaledDt) || unscaledDt <= 0f)
                return;
            if (s_hdrHoldRemaining <= 0f && s_hdrReleaseRemaining <= 0f && s_hdrMusicDuckDb == 0f)
                return;

            float remainingDt = unscaledDt;
            if (s_hdrHoldRemaining > 0f)
            {
                if (remainingDt < s_hdrHoldRemaining)
                {
                    s_hdrHoldRemaining -= remainingDt;
                    return;
                }

                remainingDt -= s_hdrHoldRemaining;
                s_hdrHoldRemaining = 0f;
                s_hdrReleaseStartDb = s_hdrMusicDuckDb;
                s_hdrReleaseRemaining = DefaultHdrMusicDuckReleaseSeconds;
            }

            if (s_hdrReleaseRemaining > 0f)
            {
                s_hdrReleaseRemaining = Mathf.Max(0f, s_hdrReleaseRemaining - remainingDt);
                float t = DefaultHdrMusicDuckReleaseSeconds > 0f
                    ? Mathf.Clamp01(s_hdrReleaseRemaining / DefaultHdrMusicDuckReleaseSeconds)
                    : 0f;
                float nextDb = s_hdrReleaseStartDb * t;
                if (s_hdrReleaseRemaining <= 0f || Mathf.Abs(nextDb) < 0.005f)
                {
                    nextDb = 0f;
                    s_hdrReleaseStartDb = 0f;
                    s_hdrReleaseRemaining = 0f;
                }

                if (!Mathf.Approximately(s_hdrMusicDuckDb, nextDb))
                {
                    s_hdrMusicDuckDb = nextDb;
                    ApplyAllToMixer();
                    OnSettingsChanged?.Invoke();
                }
            }
        }

        public static float GetHdrDuckMultiplier(AudioBus bus)
        {
            if (bus != AudioBus.Music || s_hdrMusicDuckDb >= -0.001f)
                return 1f;
            return DecibelsToLinear(s_hdrMusicDuckDb);
        }

        /// <summary>
        /// Returns effective combined linear gain [0, 1] including mute, Master volume,
        /// per-bus volume, active pause-menu ducking, VO sidechain ducking, and HDR micro-ducking.
        /// </summary>
        public static float GetEffectiveLinearGain(AudioBus bus)
        {
            EnsureInitialized();
            if (s_isMuted)
                return 0f;

            float busVol = bus == AudioBus.Master ? 1f : GetBusVolume(bus);
            float duck = GetPauseDuckMultiplier(bus) * GetVoDuckMultiplier(bus) * GetHdrDuckMultiplier(bus);
            return Mathf.Clamp01(s_masterVolume * busVol * duck);
        }

        /// <summary>
        /// Multiplier to apply directly on an AudioSource when no AudioMixerGroup is routed
        /// (prevents double-attenuation once MasterAudioMixer is bound).
        /// </summary>
        public static float GetFallbackSourceMultiplier(AudioBus bus, AudioSource source = null)
        {
            if (source != null && source.outputAudioMixerGroup != null && HasMixer)
                return 1f;
            return GetEffectiveLinearGain(bus);
        }

        public static AudioMixerGroup GetGroup(AudioBus bus)
        {
            AudioMixer mixer = Mixer;
            if (mixer == null)
                return null;

            if (s_groupCache.TryGetValue(bus, out AudioMixerGroup cached) && cached != null)
                return cached;

            string groupName = GetGroupName(bus);
            AudioMixerGroup[] matches = mixer.FindMatchingGroups(groupName);
            AudioMixerGroup resolved = null;
            if (matches != null)
            {
                for (int i = 0; i < matches.Length; i++)
                {
                    if (matches[i] != null && string.Equals(matches[i].name, groupName, StringComparison.Ordinal))
                    {
                        resolved = matches[i];
                        break;
                    }
                }
                if (resolved == null && matches.Length > 0)
                    resolved = matches[0];
            }

            if (resolved != null)
                s_groupCache[bus] = resolved;

            return resolved;
        }

        public static string GetGroupName(AudioBus bus) => bus switch
        {
            AudioBus.Master => GroupMaster,
            AudioBus.Music => GroupMusic,
            AudioBus.SfxGameplay => GroupSfxGameplay,
            AudioBus.SfxUi => GroupSfxUi,
            AudioBus.Vo => GroupVo,
            AudioBus.Ambience => GroupAmbience,
            _ => GroupMaster
        };

        public static string GetMixerParameterName(AudioBus bus) => bus switch
        {
            AudioBus.Master => ParamMasterVol,
            AudioBus.Music => ParamMusicVol,
            AudioBus.SfxGameplay => ParamSfxVol,
            AudioBus.SfxUi => ParamUiVol,
            AudioBus.Vo => ParamVoVol,
            AudioBus.Ambience => ParamAmbienceVol,
            _ => ParamMasterVol
        };

        public static void ApplyAllToMixer()
        {
            AudioMixer mixer = Mixer;
            if (mixer == null)
                return;

            float masterLinear = s_isMuted ? 0f : s_masterVolume;
            mixer.SetFloat(ParamMasterVol, LinearToDecibels(masterLinear));
            mixer.SetFloat(ParamMusicVol, LinearToDecibels(
                s_musicVolume *
                GetPauseDuckMultiplier(AudioBus.Music) *
                GetVoDuckMultiplier(AudioBus.Music) *
                GetHdrDuckMultiplier(AudioBus.Music)));
            mixer.SetFloat(ParamSfxVol, LinearToDecibels(s_sfxVolume * GetPauseDuckMultiplier(AudioBus.SfxGameplay)));
            mixer.SetFloat(ParamUiVol, LinearToDecibels(s_uiVolume * GetPauseDuckMultiplier(AudioBus.SfxUi)));
            mixer.SetFloat(ParamVoVol, LinearToDecibels(s_voVolume * GetPauseDuckMultiplier(AudioBus.Vo)));
            mixer.SetFloat(ParamAmbienceVol, LinearToDecibels(s_ambienceVolume * GetPauseDuckMultiplier(AudioBus.Ambience) * GetVoDuckMultiplier(AudioBus.Ambience)));
        }

        /// <summary>
        /// Returns true when a caption cue is a non-gameplay UI click or raw internal SFX key
        /// (e.g., <c>SFX.UiConfirm</c>, <c>SFX_UiCancel</c>, <c>UiHover</c>) that must never
        /// leak onto the player closed-caption toast.
        /// </summary>
        public static bool ShouldSuppressCaption(string eventKey, string displayText, AudioBus bus)
        {
            if (bus == AudioBus.SfxUi)
                return true;

            if (string.IsNullOrWhiteSpace(displayText))
                return true;

            string trimmedDisplay = displayText.Trim();
            if (trimmedDisplay.StartsWith("SFX.", StringComparison.OrdinalIgnoreCase) ||
                trimmedDisplay.StartsWith("SFX_", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (IsUiClickCaptionToken(trimmedDisplay) || IsUiClickCaptionToken(eventKey))
                return true;

            return false;
        }

        private static bool IsUiClickCaptionToken(string token)
        {
            if (string.IsNullOrWhiteSpace(token))
                return false;

            string s = token.Trim();
            return s.IndexOf("UiConfirm", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   s.IndexOf("UiCancel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   s.IndexOf("UiHover", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Emits a closed-caption / directional sound-radar cue for accessibility listeners.
        /// Suppresses non-gameplay UI click keys and raw internal <c>SFX.</c>/<c>SFX_</c> keys.
        /// </summary>
        public static void EmitCaption(
            string eventKey,
            string displayText,
            AudioBus bus,
            AudioPriority priority,
            float panStereo = 0f)
        {
            if (ShouldSuppressCaption(eventKey, displayText, bus))
                return;

            Action<AudioCaptionEvent> handler = OnAudioCaptionEvent;
            if (handler == null)
                return;

            float effectivePan = MonoDownmix ? 0f : Mathf.Clamp(panStereo, -1f, 1f);
            handler.Invoke(new AudioCaptionEvent(
                eventKey,
                displayText,
                bus,
                priority,
                effectivePan,
                Time.unscaledTime));
        }

        /// <summary>
        /// Marks the first player key/mouse/touch gesture (critical for WebGL AudioContext autoplay unlock)
        /// and notifies listeners (e.g., CombatAudioHub) to resume any suspended looping sources.
        /// </summary>
        public static void NotifyUserGesture()
        {
            if (s_userGestureUnlocked)
                return;

            s_userGestureUnlocked = true;
            ApplyAllToMixer();
            OnUserGestureUnlocked?.Invoke();
        }
    }
}
