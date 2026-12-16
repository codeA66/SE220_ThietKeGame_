using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace DeadCells.Core.Audio
{
    /// <summary>
    /// Pooled 2D SFX dispatcher with per-event polyphony cap (&lt;= 4), retrigger cooldown (&gt;= 40 ms),
    /// priority-based voice stealing (Critical &gt; High &gt; Normal &gt; Low), pitch randomization,
    /// horizontal stereo pan clamping, AudioMixer routing, pause ducking, WebGL first-gesture unlock,
    /// and a toggleable looping dungeon ambient bed.
    /// Null-safe when no scene instance exists (e.g. unit tests).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CombatAudioHub : MonoBehaviour
    {
        public const int PoolSize = 8;
        public const int MaxEventPolyphony = 4;
        public const float MinRetriggerMs = 40f;
        public const float MaxPanStereo = 0.65f;
        public const float DefaultCombatPitchJitter = 0.05f;
        private const float AmbientVolume = 0.18f;

        private struct VoiceSlot
        {
            public int EventKey;
            public AudioPriority Priority;
            public AudioBus Bus;
            public double StartTime;
            public double EndTime;
            public float BaseVolume;
            public bool PausedByMenu;
        }

        private static CombatAudioHub _instance;
        private static bool s_sceneHookRegistered;
        private static bool s_proceduralAmbientEnabled = true;
        private static double? s_unscaledClockOverride;

        // Cached reflection handles for Unity.InputSystem first-gesture probe (Core.asmdef has zero package refs).
        private static bool s_gestureProbeInitialized;
        private static PropertyInfo s_keyboardCurrentProp;
        private static PropertyInfo s_keyboardAnyKeyProp;
        private static PropertyInfo s_mouseCurrentProp;
        private static PropertyInfo s_mouseLeftProp;
        private static PropertyInfo s_mouseRightProp;
        private static PropertyInfo s_touchCurrentProp;
        private static PropertyInfo s_touchPrimaryProp;
        private static PropertyInfo s_touchPressProp;
        private static PropertyInfo s_buttonWasPressedProp;

        private AudioSource[] _sfxPool;
        private VoiceSlot[] _voiceSlots;
        private readonly Dictionary<int, double> _lastTriggerByEvent = new();
        private AudioSource _ambientSource;
        private int _nextIndex;
        private float _ambientMultiplier = 1f;
        private float _ambientFadeStart = 1f;
        private float _ambientFadeTarget = 1f;
        private float _ambientFadeDuration;
        private float _ambientFadeElapsed;
        private bool _isFadingAmbient;
        private bool _settingsSubscribed;

        public static bool HasInstance => _instance != null;
        public static float AmbientMultiplier => _instance != null ? _instance._ambientMultiplier : 1f;
        public static bool IsProceduralAmbientEnabled => s_proceduralAmbientEnabled;

        private static double CurrentUnscaledTime => s_unscaledClockOverride ?? Time.unscaledTimeAsDouble;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _instance = null;
            s_proceduralAmbientEnabled = true;
            s_unscaledClockOverride = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterSceneHook()
        {
            if (s_sceneHookRegistered)
                return;
            s_sceneHookRegistered = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            EnsureInPlayableScene();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureInPlayableScene()
        {
            if (!Application.isPlaying || _instance != null)
                return;
            if (FindAnyObjectByType<CombatAudioHub>() != null)
                return;
            if (FindAnyObjectByType<AudioListener>() != null)
                new GameObject("CombatAudioHub").AddComponent<CombatAudioHub>();
        }

        public static void SetUnscaledClockOverrideForTests(double? unscaledSeconds)
        {
            s_unscaledClockOverride = unscaledSeconds;
        }

        public static void SetProceduralAmbientEnabled(bool enabled)
        {
            s_proceduralAmbientEnabled = enabled;
            if (_instance != null)
                _instance.ApplyProceduralAmbientState();
        }

        public static float ComputeWorldPan(Vector3 worldPosition)
        {
            if (AudioSettingsService.MonoDownmix)
                return 0f;

            Camera cam = Camera.main;
            if (cam == null)
                return 0f;

            float halfWidth = cam.orthographic
                ? Mathf.Max(0.5f, cam.orthographicSize * cam.aspect)
                : 10f;
            float normalized = (worldPosition.x - cam.transform.position.x) / halfWidth;
            return Mathf.Clamp(normalized * MaxPanStereo, -MaxPanStereo, MaxPanStereo);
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

            AudioMixerGroup sfxGroup = AudioSettingsService.GetGroup(AudioBus.SfxGameplay);
            AudioMixerGroup ambGroup = AudioSettingsService.GetGroup(AudioBus.Ambience);

            _sfxPool = new AudioSource[PoolSize];
            _voiceSlots = new VoiceSlot[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                var child = new GameObject($"SFX_{i}");
                child.transform.SetParent(transform, false);
                var src = child.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 0f;
                src.outputAudioMixerGroup = sfxGroup;
                _sfxPool[i] = src;
            }

            var ambientGo = new GameObject("AmbientLoop");
            ambientGo.transform.SetParent(transform, false);
            _ambientSource = ambientGo.AddComponent<AudioSource>();
            _ambientSource.playOnAwake = false;
            _ambientSource.loop = true;
            _ambientSource.spatialBlend = 0f;
            _ambientSource.outputAudioMixerGroup = ambGroup;
            _ambientSource.clip = ProceduralSfxLibrary.GetAmbientLoopClip();
            ApplyAmbientMultiplier(_ambientMultiplier);
            ApplyProceduralAmbientState();

            SubscribeSettings();
        }

        private void OnDestroy()
        {
            UnsubscribeSettings();
            if (_instance == this)
            {
                _ambientMultiplier = 1f;
                _isFadingAmbient = false;
                _lastTriggerByEvent.Clear();
                _instance = null;
            }
        }

        private void Update()
        {
            float unscaledDt = Time.unscaledDeltaTime;
            if (_isFadingAmbient)
                TickAmbientFade(unscaledDt);

            AudioSettingsService.TickHdrDuck(Mathf.Min(Mathf.Max(0f, unscaledDt), 0.05f));

            if (Application.isPlaying && !AudioSettingsService.HasUserGestureUnlocked && DetectUserGestureThisFrame())
                AudioSettingsService.NotifyUserGesture();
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
            ApplyAmbientMultiplier(_ambientMultiplier);

            if (_sfxPool == null || _voiceSlots == null)
                return;

            bool pauseDucked = AudioSettingsService.IsPauseDucked;
            for (int i = 0; i < _sfxPool.Length; i++)
            {
                AudioSource src = _sfxPool[i];
                if (src == null)
                    continue;

                ref VoiceSlot slot = ref _voiceSlots[i];
                if (slot.Bus == AudioBus.SfxGameplay)
                {
                    if (pauseDucked && src.isPlaying)
                    {
                        src.Pause();
                        slot.PausedByMenu = true;
                    }
                    else if (!pauseDucked && slot.PausedByMenu)
                    {
                        slot.PausedByMenu = false;
                        src.UnPause();
                    }
                }

                if (slot.EventKey != 0)
                {
                    float fallbackGain = AudioSettingsService.GetFallbackSourceMultiplier(slot.Bus, src);
                    src.volume = Mathf.Clamp01(slot.BaseVolume * fallbackGain);
                }
            }
        }

        private void HandleUserGestureUnlocked()
        {
            if (!Application.isPlaying || !s_proceduralAmbientEnabled || _ambientSource == null)
                return;
            if (_ambientSource.clip != null && !_ambientSource.isPlaying)
                _ambientSource.Play();
        }

        private void ApplyProceduralAmbientState()
        {
            if (_ambientSource == null)
                return;

            if (!s_proceduralAmbientEnabled)
            {
                if (_ambientSource.isPlaying)
                    _ambientSource.Stop();
                return;
            }

            if (Application.isPlaying && _ambientSource.clip != null && !_ambientSource.isPlaying)
                _ambientSource.Play();
        }

        public static void SetAmbientMultiplier(float multiplier)
        {
            if (_instance == null)
                return;
            _instance._isFadingAmbient = false;
            _instance.ApplyAmbientMultiplier(multiplier);
        }

        public static void FadeAmbient(float targetMultiplier, float duration)
        {
            if (_instance == null)
                return;
            float clampedTarget = Mathf.Clamp01(targetMultiplier);
            if (duration <= 0f)
            {
                SetAmbientMultiplier(clampedTarget);
                return;
            }

            _instance._ambientFadeStart = _instance._ambientMultiplier;
            _instance._ambientFadeTarget = clampedTarget;
            _instance._ambientFadeDuration = duration;
            _instance._ambientFadeElapsed = 0f;
            _instance._isFadingAmbient = true;
        }

        public void TickAmbientFade(float deltaTime)
        {
            if (!_isFadingAmbient || deltaTime <= 0f)
                return;

            _ambientFadeElapsed += deltaTime;
            float t = Mathf.Clamp01(_ambientFadeElapsed / _ambientFadeDuration);
            ApplyAmbientMultiplier(Mathf.Lerp(_ambientFadeStart, _ambientFadeTarget, t));
            if (t >= 1f)
                _isFadingAmbient = false;
        }

        private void ApplyAmbientMultiplier(float multiplier)
        {
            _ambientMultiplier = Mathf.Clamp01(multiplier);
            if (_ambientSource != null)
            {
                float fallbackGain = AudioSettingsService.GetFallbackSourceMultiplier(AudioBus.Ambience, _ambientSource);
                _ambientSource.volume = AmbientVolume * _ambientMultiplier * fallbackGain;
            }
        }

        public static void Play(SfxId id, float volumeScale = 1f)
        {
            TryPlay(id, volumeScale);
        }

        public static bool TryPlay(
            SfxId id,
            float volumeScale = 1f,
            float panStereo = 0f,
            AudioPriority? priorityOverride = null)
        {
            if (_instance == null)
                return false;

            AudioClip clip = ProceduralSfxLibrary.GetClip(id);
            if (clip == null)
                return false;

            AudioBus bus = ResolveBus(id);
            AudioPriority priority = priorityOverride ?? ResolvePriority(id);
            float pitchJitter = ResolvePitchJitter(id);
            int eventKey = unchecked((int)id + 1);
            return _instance.PlayVoiceInternal(
                clip,
                eventKey,
                volumeScale,
                pitchJitter,
                panStereo,
                priority,
                bus,
                captionKey: $"sfx_{id}",
                captionText: ResolveCaptionText(id));
        }

        /// <summary>
        /// Routes an external AudioClip through the hub's polyphony cap, retrigger cooldown,
        /// priority-based voice stealing, pitch randomization, stereo pan clamp, and AudioMixer bus.
        /// </summary>
        public static bool PlayClip(
            AudioClip clip,
            float volume = 1f,
            float pitchJitter = 0f,
            float panStereo = 0f,
            AudioPriority priority = AudioPriority.Normal,
            AudioBus bus = AudioBus.SfxGameplay,
            string captionKey = null,
            string captionText = null,
            float pitchBase = 1f)
        {
            if (_instance == null || clip == null)
                return false;

            int eventKey = ComputeClipEventKey(clip, bus);

            return _instance.PlayVoiceInternal(
                clip,
                eventKey,
                volume,
                pitchJitter,
                panStereo,
                priority,
                bus,
                captionKey ?? clip.name,
                captionText,
                pitchBase);
        }

        public int GetActiveVoiceCountForClip(AudioClip clip, AudioBus bus = AudioBus.SfxGameplay)
        {
            if (clip == null)
                return 0;
            return CountActiveVoicesForEvent(ComputeClipEventKey(clip, bus), CurrentUnscaledTime);
        }

        private static int ComputeClipEventKey(AudioClip clip, AudioBus bus)
        {
            int eventKey = unchecked((clip.GetEntityId().GetHashCode() ^ 0x5A3C19) ^ ((int)bus * 397));
            return eventKey == 0 ? 1 : eventKey;
        }

        public int GetActiveVoiceCountForSfx(SfxId id)
        {
            return CountActiveVoicesForEvent(unchecked((int)id + 1), CurrentUnscaledTime);
        }

        private bool PlayVoiceInternal(
            AudioClip clip,
            int eventKey,
            float volumeScale,
            float pitchJitter,
            float panStereo,
            AudioPriority priority,
            AudioBus bus,
            string captionKey,
            string captionText,
            float pitchBase = 1f)
        {
            if (_sfxPool == null || _sfxPool.Length == 0 || _voiceSlots == null || clip == null)
                return false;

            if (AudioSettingsService.IsPauseDucked && bus == AudioBus.SfxGameplay)
                return false;

            double now = CurrentUnscaledTime;
            double minCooldownSec = MinRetriggerMs * 0.001;
            if (_lastTriggerByEvent.TryGetValue(eventKey, out double lastTime) &&
                (now - lastTime) < minCooldownSec)
            {
                return false;
            }

            int slotIndex = AcquireVoiceSlot(eventKey, priority, now);
            if (slotIndex < 0)
                return false;

            AudioSource src = _sfxPool[slotIndex];
            if (src == null)
                return false;

            float clampedVolume = Mathf.Clamp01(volumeScale);
            float clampedPitchBase = float.IsNaN(pitchBase) ? 1f : Mathf.Clamp(pitchBase, 0.5f, 1.5f);
            float clampedJitter = Mathf.Clamp(Mathf.Abs(pitchJitter), 0f, 0.07f);
            float jitterFactor = clampedJitter > 0.0001f
                ? UnityEngine.Random.Range(1f - clampedJitter, 1f + clampedJitter)
                : 1f;
            float pitch = clampedPitchBase * jitterFactor;
            float clampedPan = AudioSettingsService.MonoDownmix
                ? 0f
                : Mathf.Clamp(panStereo, -MaxPanStereo, MaxPanStereo);

            src.Stop();
            src.outputAudioMixerGroup = AudioSettingsService.GetGroup(bus);
            src.clip = clip;
            src.pitch = pitch;
            src.panStereo = clampedPan;
            float fallbackGain = AudioSettingsService.GetFallbackSourceMultiplier(bus, src);
            src.volume = Mathf.Clamp01(clampedVolume * fallbackGain);
            src.Play();

            double durationSec = clip.length > 0.01f ? clip.length / Mathf.Max(0.25f, pitch) : 0.12;
            _voiceSlots[slotIndex] = new VoiceSlot
            {
                EventKey = eventKey,
                Priority = priority,
                Bus = bus,
                StartTime = now,
                EndTime = now + durationSec,
                BaseVolume = clampedVolume,
                PausedByMenu = false
            };
            _lastTriggerByEvent[eventKey] = now;
            _nextIndex = (slotIndex + 1) % _sfxPool.Length;

            if (bus == AudioBus.SfxGameplay && priority == AudioPriority.Critical)
                AudioSettingsService.TriggerHdrMusicDuck();

            if (!string.IsNullOrEmpty(captionText) || priority >= AudioPriority.High)
            {
                AudioSettingsService.EmitCaption(
                    captionKey ?? clip.name,
                    string.IsNullOrEmpty(captionText) ? clip.name : captionText,
                    bus,
                    priority,
                    clampedPan);
            }

            return true;
        }

        private int AcquireVoiceSlot(int eventKey, AudioPriority incomingPriority, double now)
        {
            int activeForEvent = 0;
            int oldestEventSlot = -1;
            double oldestEventStart = double.MaxValue;

            for (int i = 0; i < _sfxPool.Length; i++)
            {
                if (!IsSlotActive(i, now))
                    continue;
                if (_voiceSlots[i].EventKey == eventKey)
                {
                    activeForEvent++;
                    if (_voiceSlots[i].StartTime < oldestEventStart)
                    {
                        oldestEventStart = _voiceSlots[i].StartTime;
                        oldestEventSlot = i;
                    }
                }
            }

            // Enforce strict per-event polyphony cap (<= 4): reuse oldest voice of this same event.
            if (activeForEvent >= MaxEventPolyphony)
                return oldestEventSlot;

            // Round-robin free slot search so sequential distinct events cycle cleanly across pooled sources.
            for (int offset = 0; offset < _sfxPool.Length; offset++)
            {
                int idx = (_nextIndex + offset) % _sfxPool.Length;
                if (!IsSlotActive(idx, now))
                    return idx;
            }

            // All pool voices active: priority-based voice stealing (never steal strictly higher priority).
            int stealIndex = -1;
            AudioPriority bestStealPriority = AudioPriority.Critical;
            float bestStealVolume = float.MaxValue;
            double bestStealStart = double.MaxValue;

            for (int i = 0; i < _sfxPool.Length; i++)
            {
                VoiceSlot slot = _voiceSlots[i];
                if (slot.Priority > incomingPriority)
                    continue;

                // Critical voices are never stolen by lower priority; same-priority steals oldest/quietest.
                if (slot.Priority == AudioPriority.Critical && incomingPriority < AudioPriority.Critical)
                    continue;

                bool better = stealIndex < 0
                    || slot.Priority < bestStealPriority
                    || (slot.Priority == bestStealPriority && slot.BaseVolume < bestStealVolume - 0.01f)
                    || (slot.Priority == bestStealPriority && Mathf.Abs(slot.BaseVolume - bestStealVolume) <= 0.01f && slot.StartTime < bestStealStart);

                if (better)
                {
                    stealIndex = i;
                    bestStealPriority = slot.Priority;
                    bestStealVolume = slot.BaseVolume;
                    bestStealStart = slot.StartTime;
                }
            }

            return stealIndex;
        }

        private int CountActiveVoicesForEvent(int eventKey, double now)
        {
            if (_sfxPool == null || _voiceSlots == null)
                return 0;
            int count = 0;
            for (int i = 0; i < _sfxPool.Length; i++)
            {
                if (IsSlotActive(i, now) && _voiceSlots[i].EventKey == eventKey)
                    count++;
            }
            return count;
        }

        private bool IsSlotActive(int index, double now)
        {
            AudioSource src = _sfxPool[index];
            VoiceSlot slot = _voiceSlots[index];
            if (slot.EventKey == 0)
                return src != null && src.isPlaying;
            if (slot.PausedByMenu)
                return true;
            if (src != null && src.isPlaying)
                return true;
            return slot.EndTime > now;
        }

        public static AudioBus ResolveBus(SfxId id) => id switch
        {
            SfxId.UiHover or SfxId.UiConfirm or SfxId.UiCancel => AudioBus.SfxUi,
            _ => AudioBus.SfxGameplay
        };

        public static AudioPriority ResolvePriority(SfxId id) => id switch
        {
            SfxId.PlayerHurt or SfxId.PlayerDeath or SfxId.PerfectDodge or SfxId.ShieldClang or SfxId.FlaskDrink => AudioPriority.Critical,
            SfxId.SwordSlash1 or SfxId.SwordSlash2 or SfxId.SwordSlash3 or SfxId.BowRelease
                or SfxId.StompImpact or SfxId.GrenadeExplode or SfxId.UiConfirm or SfxId.UiCancel => AudioPriority.High,
            SfxId.Land or SfxId.FootstepStone or SfxId.UiHover => AudioPriority.Low,
            _ => AudioPriority.Normal
        };

        private static float ResolvePitchJitter(SfxId id) => id switch
        {
            SfxId.UiHover or SfxId.UiConfirm or SfxId.UiCancel => 0.02f,
            _ => DefaultCombatPitchJitter
        };

        private static string ResolveCaptionText(SfxId id) => id switch
        {
            SfxId.PlayerHurt => "[Player Hurt]",
            SfxId.PlayerDeath => "[Player Defeated]",
            SfxId.PerfectDodge => "[Perfect Dodge]",
            SfxId.ShieldClang => "[Shield Parry]",
            SfxId.GrenadeExplode => "[Explosion]",
            SfxId.ChestHeal => "[Heal]",
            SfxId.FlaskDrink => "[Health Flask Used]",
            SfxId.SwitchDoorOpen => "[Door Opens]",
            SfxId.TeleportWarp => "[Teleport]",
            _ => null
        };

        private static bool DetectUserGestureThisFrame()
        {
            if (!s_gestureProbeInitialized)
                InitializeGestureProbe();

            return WasInputSystemButtonPressed(s_keyboardCurrentProp, s_keyboardAnyKeyProp) ||
                WasInputSystemButtonPressed(s_mouseCurrentProp, s_mouseLeftProp) ||
                WasInputSystemButtonPressed(s_mouseCurrentProp, s_mouseRightProp) ||
                WasTouchPrimaryPressed();
        }

        private static void InitializeGestureProbe()
        {
            s_gestureProbeInitialized = true;
            try
            {
                Type kbType = Type.GetType("UnityEngine.InputSystem.Keyboard, Unity.InputSystem");
                if (kbType != null)
                {
                    s_keyboardCurrentProp = kbType.GetProperty("current", BindingFlags.Public | BindingFlags.Static);
                    s_keyboardAnyKeyProp = kbType.GetProperty("anyKey", BindingFlags.Public | BindingFlags.Instance);
                }

                Type mouseType = Type.GetType("UnityEngine.InputSystem.Mouse, Unity.InputSystem");
                if (mouseType != null)
                {
                    s_mouseCurrentProp = mouseType.GetProperty("current", BindingFlags.Public | BindingFlags.Static);
                    s_mouseLeftProp = mouseType.GetProperty("leftButton", BindingFlags.Public | BindingFlags.Instance);
                    s_mouseRightProp = mouseType.GetProperty("rightButton", BindingFlags.Public | BindingFlags.Instance);
                }

                Type touchType = Type.GetType("UnityEngine.InputSystem.Touchscreen, Unity.InputSystem");
                if (touchType != null)
                {
                    s_touchCurrentProp = touchType.GetProperty("current", BindingFlags.Public | BindingFlags.Static);
                    s_touchPrimaryProp = touchType.GetProperty("primaryTouch", BindingFlags.Public | BindingFlags.Instance);
                    if (s_touchPrimaryProp != null)
                        s_touchPressProp = s_touchPrimaryProp.PropertyType.GetProperty("press", BindingFlags.Public | BindingFlags.Instance);
                }

                Type buttonType = Type.GetType("UnityEngine.InputSystem.Controls.ButtonControl, Unity.InputSystem");
                if (buttonType != null)
                    s_buttonWasPressedProp = buttonType.GetProperty("wasPressedThisFrame", BindingFlags.Public | BindingFlags.Instance);
            }
            catch
            {
                // Keep null-safe if InputSystem package is stripped or unavailable.
            }
        }

        private static bool WasInputSystemButtonPressed(PropertyInfo deviceCurrentProp, PropertyInfo controlProp)
        {
            if (deviceCurrentProp == null || controlProp == null || s_buttonWasPressedProp == null)
                return false;
            object device = deviceCurrentProp.GetValue(null);
            if (device == null)
                return false;
            object control = controlProp.GetValue(device);
            if (control == null)
                return false;
            return s_buttonWasPressedProp.GetValue(control) is bool pressed && pressed;
        }

        private static bool WasTouchPrimaryPressed()
        {
            if (s_touchCurrentProp == null || s_touchPrimaryProp == null || s_touchPressProp == null || s_buttonWasPressedProp == null)
                return false;
            object touch = s_touchCurrentProp.GetValue(null);
            if (touch == null)
                return false;
            object primary = s_touchPrimaryProp.GetValue(touch);
            if (primary == null)
                return false;
            object press = s_touchPressProp.GetValue(primary);
            if (press == null)
                return false;
            return s_buttonWasPressedProp.GetValue(press) is bool pressed && pressed;
        }
    }
}
