using System;
using System.Collections.Generic;
using System.Threading;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.RunFlow;
using DeadCells.VFX;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Encounter orchestrator for DeathArena.unity.
    /// Runs at execution order +50 (strictly after RunSession [-50] and DarkFantasyHud [0]) so HUD
    /// visibility toggles during arrival/intro are never overwritten by DarkFantasyHud.Start().
    /// Single owner for EnterDeathArenaSequence, EnterRoomDeathBossSequence, multi-phase handoffs,
    /// DefeatSequence, BossDoor/DAExit locking, and full cleanup on defeat/abort/unload.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(50)]
    public sealed class BossEncounterController : MonoBehaviour
    {
        [Header("Ordered Encounter Phases")]
        [SerializeField] private MonoBehaviour[] _phaseBehaviours = Array.Empty<MonoBehaviour>();
        [SerializeField] private BossDeathData _data;

        [Header("Core Scene References")]
        [SerializeField] private RunSession _runSession;
        [SerializeField] private PlayerController _player;
        [SerializeField] private PlayerInputReader _playerInput;
        [SerializeField] private DeathArenaBounds _bounds;
        [SerializeField] private CameraFollow2D _cameraFollow;
        [SerializeField] private HitStop _hitStop;
        [SerializeField] private VfxSpawner _vfxSpawner;

        [Header("Arena Walls, BossDoor & DAExit")]
        [SerializeField] private DeathArenaWall _leftArenaWall;
        [SerializeField] private DeathArenaWall _rightArenaWall;
        [SerializeField] private DeathArenaWall _bossDoorWall;
        [SerializeField] private Collider2D _bossDoorCollider;
        [SerializeField] private GameObject _bossDoorVisual;
        [SerializeField] private LevelExitTrigger _exitTrigger;

        [Header("HUD & Screen Overlays")]
        [SerializeField] private BossHealthBarHud _bossHealthBarHud;
        [SerializeField] private BossScreenFadeOverlay _fadeOverlay;
        [SerializeField] private BossScreenFlashOverlay _flashOverlay;
        [SerializeField] private CanvasGroup _ultiDarknessOverlay;
        [SerializeField] private GameObject _ultiDarknessObject;
        [SerializeField] private SpriteRenderer _ultiDarknessBackdrop;
        [SerializeField] private CanvasGroup _ultiEdgeVignette;
        [SerializeField] private CanvasGroup _bossTitleCanvasGroup;
        [SerializeField] private BossCinematicLetterboxOverlay _cinematicLetterbox;
        [SerializeField] private DeathDefeatLightningFx _defeatLightningFx;
        [SerializeField] private DefeatScreen _defeatScreen;

        [Header("Cinematics & Audio")]
        [SerializeField] private DeathChainEntity _chainPrefab;
        [SerializeField] private Transform _shadowBackground;
        [SerializeField] private Transform _shadowForeground;
        [SerializeField] private AudioSource _musicIntroSource;
        [SerializeField] private AudioSource _musicLoopSource;
        [SerializeField] private AudioSource _sfxSource;
        [SerializeField] private AudioSource _arenaAmbienceSource;
        [SerializeField, Min(1f)] private float _arrivalDiveSpeed = EnterDeathArenaSequence.DefaultDiveSpeed;

        [Header("Phase 2 Handoff, Audio & Sky")]
        [SerializeField] private EncounterPhaseHandoffMode _phaseHandoffMode = EncounterPhaseHandoffMode.Immediate;
        [SerializeField] private Collider2D _phase2AmbushTrigger;
        [SerializeField] private AudioSource _musicOverdriveSource;
        [SerializeField] private AudioSource _voSource;
        [SerializeField] private DeathArenaSkyRig _skyRig;
        [SerializeField] private BossDeathPhase2Data _phase2Data;

        [Header("Phase 2 Diegetic Vitality Remnant Orb")]
        [SerializeField] private Transform _vitalityRemnantRoot;
        [SerializeField] private SpriteRenderer _vitalityRemnantRenderer;
        [SerializeField] private Light2D _vitalityRemnantLight;
        [SerializeField] private CircleCollider2D _vitalityRemnantCollider;

        public const float DefaultAmbushFallbackMinX = 10.50f;
        public const float AmbushHeroClampMaxX = 11.60f;
        private const int DefaultBetweenPhaseFlaskRefill = 2;
        private const float DefaultBetweenPhaseHealRatio = 0.30f;
        private const float DefaultMusicVolume = 0.75f;
        private const float DefaultArenaAmbienceVolume = 0.45f;
        private const float DefeatMusicFadeOutSeconds = 0.80f;
        private const float StopMusicFadeOutSeconds = 0.60f;
        private const double MusicDspScheduleLeadSeconds = 0.08;
        private const double DefaultPhase2IntroDspLeadSeconds = 0.05;
        private const double StreamingSkipIntroDspScheduleLeadSeconds = 0.25;
        private const double DefaultPhase2OverdriveBarSeconds = 1.60;
        private const double OverdriveHalfBarFallbackThresholdSeconds = 1.20;
        private const float DistantStormMin2ASeconds = 6.5f;
        private const float DistantStormMax2ASeconds = 14.0f;
        private const float DistantStormMin2BSeconds = 4.0f;
        private const float DistantStormMax2BSeconds = 9.0f;
        private const float CorpseRimFlickerTriggerX = 6.0f;
        private const float CorpseRimFlickerDurationSeconds = 0.15f;
        private const float CorpseRimBaseIntensity = 0.35f;
        private const float CorpseRimPeakIntensity = 0.65f;
        private const float VitalityOrbMagnetRadius = 2.8f;
        private const float VitalityOrbCollectRadius = 1.15f;
        private const float VitalityOrbBobHz = 1.1f;
        private const float VitalityOrbBobAmplitude = 0.14f;
        private const float VitalityOrbFrameRate = 8f;
        private static readonly Color CorpseRimPurpleColor = new Color32(157, 120, 255, 255); // #9D78FF
        private static readonly Color CorpseRimGoldColor = new Color32(217, 167, 74, 255);    // #D9A74A
        private static readonly Color VitalityOrbLightColor = new Color32(108, 232, 198, 255); // #6CE8C6

        private readonly List<IBossPhase> _phases = new List<IBossPhase>(2);

        private CancellationTokenSource _sequenceCts;
        private Awaitable _activeSequenceTask;
        private int _currentPhaseIndex = -1;
        private IBossPhase _pendingCompletedPhase;
        private bool _arrivalPlayed;
        private bool _encounterStarted;
        private bool _defeatStarted;
        private bool _phaseTransitionInProgress;
        private bool _isAborted;
        private bool _sessionEventsBound;
        private DefeatScreen _boundDefeatScreen;
        private Collider2D _cachedPlayerCollider;
        private AudioClip _baseArenaAmbienceClip;
        private IBossPhase _subscribedPhase;
        private DeathPhase2Controller _subscribedPhase2;
        private bool _bossMusicPlaying;
        private bool _waitingForLoopTransition;
        private double _phase2LoopStartDsp;
        private bool _phase2OverdriveWaitBeat;
        private double _phase2OverdriveFadeStartDsp;
        private bool _phase2OverdriveFading;
        private float _phase2OverdriveFadeElapsed;
        private float _voDuckNormalized;
        private float _voHoldRemaining;
        private bool _wasMenuPaused;
        private bool _voPausedByMenu;
        private bool _sfxPausedByMenu;
        private float _distantStormTimer;
        private bool _distantStormUseAltClip;
        private bool _corpseRimFlickerTriggered;
        private float _corpseRimFlickerRemaining;
        private Light2D _corpseFlickerLight;
        private Color _corpseFlickerRestoreColor = CorpseRimPurpleColor;
        private float _corpseFlickerRestoreIntensity = CorpseRimBaseIntensity;
        private VitalityRemnantOrbRig _vitalityOrbRig;
        private DawnExitGlowRig _dawnExitGlowRig;

        private const float Phase2OverdriveSwellSeconds = 1.60f;
        private const float Phase2OverdriveMaxGainRatio = 0.85f;
        private const float VoDuckAttackSeconds = 0.04f;
        private const float VoDuckReleaseSeconds = 0.22f;

        private float _musicIntroBaseVolume = DefaultMusicVolume;
        private float _musicLoopBaseVolume = DefaultMusicVolume;
        private float _musicOverdriveBaseVolume = DefaultMusicVolume;
        private float _arenaAmbienceBaseVolume = DefaultArenaAmbienceVolume;
        private bool _isFadingMusic;
        private float _musicFadeStartIntroVol;
        private float _musicFadeStartLoopVol;
        private float _musicFadeStartOverdriveVol;
        private float _musicFadeDuration;
        private float _musicFadeElapsed;
        private bool _restoreAmbientAfterMusicFade;
        private bool _isFadingAmbience;
        private float _ambienceFadeStart;
        private float _ambienceFadeTarget;
        private float _ambienceFadeDuration;
        private float _ambienceFadeElapsed;

        public Func<float, CancellationToken, Awaitable> WaitUnscaled { get; set; }
        public Func<float> UnscaledDeltaTimeProvider { get; set; }
        public Func<IBossPhase, IBossPhase, CancellationToken, Awaitable> PhaseTransitionSequence { get; set; }
        public Action ClearStrayProjectilesCallback { get; set; }

        public IReadOnlyList<IBossPhase> Phases => _phases;
        public int CurrentPhaseIndex => _currentPhaseIndex;
        public IBossPhase ActivePhase => (_currentPhaseIndex >= 0 && _currentPhaseIndex < _phases.Count) ? _phases[_currentPhaseIndex] : null;
        public BossEncounterState State { get; private set; }
        public EncounterPhaseHandoffMode PhaseHandoffMode => _phaseHandoffMode;
        public bool ArrivalPlayed => _arrivalPlayed;
        public bool EncounterStarted => _encounterStarted;
        public bool DefeatStarted => _defeatStarted;
        public bool IsEncounterCompleted { get; private set; }
        public bool IsExitUnlocked { get; private set; }
        public bool IsFakeVictoryDoorUnlocked { get; private set; }
        public bool IsVitalityRemnantAvailable { get; private set; }
        public bool VitalityRemnantCollected { get; private set; }
        public bool IsVitalityRemnantOrbVisible => _vitalityOrbRig != null && _vitalityOrbRig.IsVisible;
        public Vector2 VitalityRemnantOrbPosition => _vitalityOrbRig != null ? _vitalityOrbRig.Position : Vector2.zero;
        public bool IsPersistentDawnGlowVisible => _dawnExitGlowRig != null && _dawnExitGlowRig.IsVisible;
        public bool CorpseRimFlickerTriggered => _corpseRimFlickerTriggered;
        public double Phase2LoopStartDsp => _phase2LoopStartDsp;
        public double Phase2OverdriveFadeStartDsp => _phase2OverdriveFadeStartDsp;
        public bool IsSequenceRunning { get; private set; }
        public bool LastIntroWasSkipped { get; private set; }
        public bool LastVictoryJinglePlayedByController { get; private set; }
        public bool IsBossMusicPlaying => _bossMusicPlaying;
        public bool IsBossMusicFadingOut => _isFadingMusic;
        public float CurrentArenaAmbienceVolume => _arenaAmbienceSource != null ? _arenaAmbienceSource.volume : 0f;
        public AudioSource ArenaAmbienceSource => _arenaAmbienceSource;
        public AudioSource VoSource => _voSource;
        public AudioSource MusicOverdriveSource => _musicOverdriveSource;
        public DeathArenaSkyRig SkyRig => _skyRig;
        public BossDeathPhase2Data Phase2Data => _phase2Data;
        public CancellationToken ActiveSequenceToken => _sequenceCts != null ? _sequenceCts.Token : CancellationToken.None;
        internal Awaitable ActiveSequenceTask => _activeSequenceTask;

        public event Action EncounterStartedEvent;
        public event Action<IBossPhase, IBossPhase> PhaseHandedOff;
        public event Action EncounterCompletedEvent;
        public event Action FakeVictoryLureEntered;
        public event Action VitalityRemnantGranted;

        public static void ResetNonMenuHitStop(HitStop hitStop)
        {
            if (BossUnscaledWait.IsMenuPaused(hitStop))
            {
                return;
            }

            if (hitStop != null && hitStop.enabled)
            {
                hitStop.enabled = false;
                hitStop.enabled = true;
            }

            Time.timeScale = 1f;
        }

        public bool CanRestoreLivePlayerHudAndControl()
        {
            bool playerAlive = _player == null || _player.Health == null || _player.Health.IsAlive;
            bool runDefeated = _runSession != null && _runSession.IsDefeated;
            bool defeatPanelShown = (_boundDefeatScreen != null && _boundDefeatScreen.IsPanelShown) ||
                                    (_defeatScreen != null && _defeatScreen.IsPanelShown);
            return playerAlive && !runDefeated && !defeatPanelShown;
        }

        private void RestoreHudAndPlayerControlIfAlive(bool onlyIfForcedLock = false, bool unblockMinimap = true)
        {
            if (unblockMinimap)
            {
                MinimapHud.SetSequenceBlocked(false);
            }

            if (!CanRestoreLivePlayerHudAndControl())
            {
                return;
            }

            DarkFantasyHud.SetVisible(true);
            if (_player != null && (!onlyIfForcedLock || _player.IsInForcedLock))
            {
                _player.RestorePlayerControlAndPhysics();
            }
        }

        private void Awake()
        {
            RebuildPhasesFromSerialized();
            ResolvePlayerInput();
            ResolveAndCacheAudioSources();
            ResetBackdropRendererImmediate();
            LockExitAndBossDoor();
        }

        private void OnEnable()
        {
            BindTerminationEvents();
        }

        private void Start()
        {
            if (_phases.Count == 0)
            {
                RebuildPhasesFromSerialized();
            }

            if (_defeatScreen == null && Application.isPlaying)
            {
                _defeatScreen = FindAnyObjectByType<DefeatScreen>(FindObjectsInactive.Include);
            }

            BindDefeatScreenEvent();
            ResolvePlayerInput();
            ResolveAndCacheAudioSources();
            if (_arenaAmbienceSource != null)
            {
                // Avoid double ambient bed: mute CombatAudioHub procedural drone when DeathArena's authored ambience is present.
                CombatAudioHub.FadeAmbient(0f, 0.25f);
            }

            LockExitAndBossDoor();
            HideBossForPreIntroIfNeeded();
            BeginArrivalIfNeeded();
        }

        private void Update()
        {
            UpdateMusicLoopTransition();

            bool menuPaused = BossUnscaledWait.IsMenuPaused(_hitStop);
            if (menuPaused)
            {
                if (!_wasMenuPaused)
                {
                    _wasMenuPaused = true;
                    PauseCutsceneSourcesForMenu();
                }

                return;
            }

            if (_wasMenuPaused)
            {
                _wasMenuPaused = false;
                ResumeCutsceneSourcesFromMenu();
            }

            float unscaledDt = Time.unscaledDeltaTime;
            TickAudioFades(unscaledDt);
            TickCorpseRimFlicker(unscaledDt);
            TickVitalityRemnantOrb(unscaledDt);
            TickDistantStormThunder(unscaledDt);

            if (Time.timeScale <= 0f)
            {
                return;
            }

            if (!_encounterStarted && !IsSequenceRunning && !_isAborted && IsPlayerInsideRoomDeathTrigger())
            {
                TriggerRoomIntro();
                return;
            }

            if (State == BossEncounterState.FakeVictoryLure && !IsSequenceRunning && !_isAborted && IsPlayerInPhase2AmbushZone())
            {
                TriggerFakeVictoryAmbush();
            }
        }

        private void OnDisable()
        {
            UnbindTerminationEvents();
            AbortAndCleanup();
        }

        private void OnDestroy()
        {
            UnbindTerminationEvents();
            AbortAndCleanup();
            _vitalityOrbRig?.Dispose();
            _vitalityOrbRig = null;
            _dawnExitGlowRig?.Dispose();
            _dawnExitGlowRig = null;
        }

        public void Configure(
            RunSession runSession,
            PlayerController player,
            DeathArenaBounds bounds,
            BossHealthBarHud bossHealthBarHud = null,
            BossScreenFadeOverlay fadeOverlay = null,
            BossScreenFlashOverlay flashOverlay = null,
            CameraFollow2D cameraFollow = null,
            HitStop hitStop = null,
            DeathArenaWall leftArenaWall = null,
            DeathArenaWall rightArenaWall = null,
            DeathArenaWall bossDoorWall = null,
            Collider2D bossDoorCollider = null,
            GameObject bossDoorVisual = null,
            LevelExitTrigger exitTrigger = null,
            CanvasGroup ultiDarknessOverlay = null,
            GameObject ultiDarknessObject = null,
            CanvasGroup bossTitleCanvasGroup = null,
            Transform shadowBackground = null,
            Transform shadowForeground = null,
            BossDeathData data = null,
            PlayerInputReader playerInput = null,
            AudioSource musicIntroSource = null,
            AudioSource musicLoopSource = null,
            AudioSource sfxSource = null,
            VfxSpawner vfxSpawner = null,
            DeathChainEntity chainPrefab = null,
            SpriteRenderer ultiDarknessBackdrop = null,
            DefeatScreen defeatScreen = null,
            BossCinematicLetterboxOverlay cinematicLetterbox = null,
            DeathDefeatLightningFx defeatLightningFx = null,
            AudioSource arenaAmbienceSource = null,
            EncounterPhaseHandoffMode phaseHandoffMode = EncounterPhaseHandoffMode.Immediate,
            Collider2D phase2AmbushTrigger = null,
            AudioSource musicOverdriveSource = null,
            AudioSource voSource = null,
            DeathArenaSkyRig skyRig = null,
            BossDeathPhase2Data phase2Data = null)
        {
            UnbindTerminationEvents();

            _runSession = runSession;
            _player = player;
            _playerInput = playerInput;
            _bounds = bounds;
            _bossHealthBarHud = bossHealthBarHud;
            _fadeOverlay = fadeOverlay;
            _flashOverlay = flashOverlay;
            _cameraFollow = cameraFollow;
            _hitStop = hitStop;
            _leftArenaWall = leftArenaWall;
            _rightArenaWall = rightArenaWall;
            _bossDoorWall = bossDoorWall;
            _bossDoorCollider = bossDoorCollider;
            _bossDoorVisual = bossDoorVisual;
            _exitTrigger = exitTrigger;
            _ultiDarknessOverlay = ultiDarknessOverlay;
            _ultiDarknessObject = ultiDarknessObject;
            _ultiDarknessBackdrop = ultiDarknessBackdrop;
            _bossTitleCanvasGroup = bossTitleCanvasGroup;
            _cinematicLetterbox = cinematicLetterbox;
            _defeatLightningFx = defeatLightningFx;
            _defeatScreen = defeatScreen;
            _shadowBackground = shadowBackground;
            _shadowForeground = shadowForeground;
            _data = data;
            _musicIntroSource = musicIntroSource;
            _musicLoopSource = musicLoopSource;
            _sfxSource = sfxSource;
            _arenaAmbienceSource = arenaAmbienceSource;
            _vfxSpawner = vfxSpawner;
            _chainPrefab = chainPrefab;
            _phaseHandoffMode = phaseHandoffMode;
            _phase2AmbushTrigger = phase2AmbushTrigger;
            _musicOverdriveSource = musicOverdriveSource;
            _voSource = voSource;
            _skyRig = skyRig;
            _phase2Data = phase2Data;

            ResolvePlayerInput();
            ResolveAndCacheAudioSources();
            if (_arenaAmbienceSource != null)
            {
                CombatAudioHub.FadeAmbient(0f, 0.25f);
            }

            LockExitAndBossDoor();

            if (isActiveAndEnabled)
            {
                BindTerminationEvents();
            }
        }

        public void SetPhases(IEnumerable<IBossPhase> phases)
        {
            UnsubscribeActivePhase();
            _phases.Clear();
            _currentPhaseIndex = -1;

            if (phases != null)
            {
                foreach (IBossPhase phase in phases)
                {
                    if (phase != null)
                    {
                        _phases.Add(phase);
                    }
                }
            }
        }

        public void BeginArrivalIfNeeded()
        {
            if (_arrivalPlayed || _isAborted)
            {
                return;
            }

            if (EnterDeathArenaSequence.ShouldRunArrival(_runSession))
            {
                _arrivalPlayed = true;
                CancellationToken ct = ResetSequenceCancellationToken();
                _activeSequenceTask = RunArrivalSequenceAsync(ct);
            }
            else
            {
                EnterDeathArenaSequence.PlacePlayerAtEntranceSpawn(_player, _bounds, _cameraFollow, _fadeOverlay);
            }
        }

        public void OnRoomDeathTriggerEntered(Collider2D other)
        {
            if (_encounterStarted || _isAborted || other == null)
            {
                return;
            }

            if (other.gameObject.layer != 7 && !other.CompareTag("Player"))
            {
                return;
            }

            TriggerRoomIntro();
        }

        public void TriggerRoomIntro()
        {
            if (_encounterStarted || _isAborted || _phases.Count == 0 ||
                BossUnscaledWait.IsMenuPaused(_hitStop))
            {
                return;
            }

            _encounterStarted = true;
            _currentPhaseIndex = 0;
            LastIntroWasSkipped = false;
            _player?.EnterTransitionLock();
            LockExitAndBossDoor();
            FadeArenaAmbience(0.20f, 0.45f);

            CancellationToken ct = ResetSequenceCancellationToken();
            _activeSequenceTask = RunRoomIntroSequenceAsync(ct);
        }

        /// <summary>
        /// Directly activates combat on the current (or first) phase.
        /// Invoked automatically when EnterRoomDeathBossSequence finishes cleanly, or directly in tests.
        /// </summary>
        public void StartEncounter()
        {
            if (_isAborted || _phases.Count == 0)
            {
                return;
            }

            if (_currentPhaseIndex < 0 || _currentPhaseIndex >= _phases.Count)
            {
                _currentPhaseIndex = 0;
            }

            _encounterStarted = true;
            State = BossEncounterState.Fighting;
            IBossPhase phase = _phases[_currentPhaseIndex];
            SubscribeActivePhase(phase);

            if (_bossHealthBarHud != null)
            {
                _bossHealthBarHud.Bind(phase.Health, phase.DisplayName);
                if (!_bossHealthBarHud.IsVisible)
                {
                    _bossHealthBarHud.SetVisible(true, immediate: false);
                }
            }

            phase.BeginCombat();
            EncounterStartedEvent?.Invoke();
        }

        public void UnlockTrueVictoryExit() => UnlockExit();

        public void UnlockExit()
        {
            IsExitUnlocked = true;
            IsFakeVictoryDoorUnlocked = false;
            IsVitalityRemnantAvailable = false;
            HideVitalityRemnantOrb();
            ResetCorpseRimFlickerState(restoreLight: true);
            DisarmPhase2AmbushTrigger();

            _leftArenaWall?.Open();
            _rightArenaWall?.Open();
            _bossDoorWall?.Open();

            if (_bossDoorCollider != null)
            {
                _bossDoorCollider.enabled = false;
            }

            if (_bossDoorVisual != null)
            {
                _bossDoorVisual.SetActive(false);
            }

            SetExitTriggerEnabled(true);
        }

        public void UnlockFakeVictoryDoor()
        {
            IsFakeVictoryDoorUnlocked = true;
            IsExitUnlocked = false;

            _leftArenaWall?.Open();
            _rightArenaWall?.Open();
            _bossDoorWall?.Open();

            if (_bossDoorCollider != null)
            {
                _bossDoorCollider.enabled = false;
            }

            if (_bossDoorVisual != null)
            {
                _bossDoorVisual.SetActive(false);
            }

            SetExitTriggerEnabled(false);

            Collider2D ambush = ResolveAmbushTrigger();
            if (ambush != null)
            {
                ambush.isTrigger = true;
                ambush.enabled = true;
            }

            IsVitalityRemnantAvailable = true;
            VitalityRemnantCollected = false;
            ResetCorpseRimFlickerState(restoreLight: false);
            PreloadPhase2MusicClips();
            SpawnVitalityRemnantOrb();

            if (_phase2Data != null && _phase2Data.Audio.FalseVictoryTremorSfx != null)
            {
                if (_sfxSource != null && _sfxSource.isActiveAndEnabled)
                {
                    _sfxSource.PlayOneShot(_phase2Data.Audio.FalseVictoryTremorSfx, 0.85f);
                }

                AudioSettingsService.EmitCaption(
                    "sfx_boss2_falsevic_tremor",
                    "[Mặt đất rung chuyển]",
                    AudioBus.SfxGameplay,
                    AudioPriority.High);
            }

            FakeVictoryLureEntered?.Invoke();
        }

        public bool TryCollectVitalityRemnant()
        {
            if (_isAborted || !IsVitalityRemnantAvailable || VitalityRemnantCollected)
            {
                return false;
            }

            if (_player == null || (_player.Health != null && !_player.Health.IsAlive))
            {
                return false;
            }

            VitalityRemnantCollected = true;
            IsVitalityRemnantAvailable = false;
            Vector2 orbPos = VitalityRemnantOrbPosition;
            HideVitalityRemnantOrb();

            BossDeathPhase2Data p2Data = ResolvePhase2Data();
            int flaskRefill = p2Data != null
                ? Mathf.Max(0, p2Data.BetweenPhaseFlaskRefill)
                : DefaultBetweenPhaseFlaskRefill;
            if (flaskRefill > 0)
            {
                _player.Flasks?.RefillCharges(flaskRefill);
            }

            float healRatio = p2Data != null
                ? Mathf.Clamp01(p2Data.BetweenPhaseHealRatio)
                : DefaultBetweenPhaseHealRatio;
            if (_player.Health != null && _player.Health.IsAlive)
            {
                int healAmount = Mathf.RoundToInt(_player.Health.Max * healRatio);
                if (healAmount > 0)
                {
                    _player.Health.Heal(healAmount);
                }
            }

            _player.Context?.Bow?.ResetShots();

            float pan = CombatAudioHub.ComputeWorldPan(orbPos != Vector2.zero ? (Vector3)orbPos : _player.transform.position);
            CombatAudioHub.TryPlay(SfxId.ChestHeal, 0.90f, pan);
            if (p2Data != null && p2Data.Audio.ShardShatterSfx != null)
            {
                CombatAudioHub.PlayClip(
                    p2Data.Audio.ShardShatterSfx,
                    volume: 0.65f,
                    pitchJitter: 0.04f,
                    panStereo: pan,
                    priority: AudioPriority.High,
                    bus: AudioBus.SfxGameplay,
                    pitchBase: 1.15f);
            }

            int healPercent = Mathf.RoundToInt(healRatio * 100f);
            AudioSettingsService.EmitCaption(
                "sfx_boss2_vitality_remnant",
                FormatVitalityRemnantCaption(flaskRefill, healPercent),
                AudioBus.SfxGameplay,
                AudioPriority.High,
                pan);

            if (_vfxSpawner != null && p2Data != null && p2Data.Vfx.LightningSparksVfx != null)
            {
                Vector2 vfxPos = orbPos != Vector2.zero ? orbPos : (Vector2)_player.transform.position + new Vector2(0f, 0.9f);
                PooledVfx burst = _vfxSpawner.PlayHandle(p2Data.Vfx.LightningSparksVfx, vfxPos, flipX: false, scale: 0.95f);
                burst?.SetTintOverride(VitalityOrbLightColor);
            }

            VitalityRemnantGranted?.Invoke();
            return true;
        }

        public void LockBossDoor()
        {
            _bossDoorWall?.Close(animate: false);
            if (_bossDoorCollider != null)
            {
                _bossDoorCollider.gameObject.layer = DeathArenaWall.GroundLayer;
                _bossDoorCollider.isTrigger = false;
                _bossDoorCollider.enabled = true;
            }

            if (_bossDoorVisual != null)
            {
                _bossDoorVisual.SetActive(true);
            }
        }

        public void ClearUltiDarkness()
        {
            ResetBackdropRendererImmediate();

            if (_ultiDarknessOverlay != null)
            {
                _ultiDarknessOverlay.alpha = 0f;
                _ultiDarknessOverlay.blocksRaycasts = false;
                _ultiDarknessOverlay.interactable = false;
            }

            if (_ultiDarknessObject != null)
            {
                _ultiDarknessObject.SetActive(false);
            }

            if (_ultiEdgeVignette != null)
            {
                _ultiEdgeVignette.alpha = 0f;
                _ultiEdgeVignette.blocksRaycasts = false;
                _ultiEdgeVignette.interactable = false;
            }
        }

        public void AbortAndCleanup()
        {
            _isAborted = true;
            State = BossEncounterState.Aborted;
            IsSequenceRunning = false;
            _phaseTransitionInProgress = false;
            _pendingCompletedPhase = null;
            IsFakeVictoryDoorUnlocked = false;
            IsVitalityRemnantAvailable = false;
            VitalityRemnantCollected = false;
            IsExitUnlocked = false;
            _distantStormTimer = 0f;
            HideVitalityRemnantOrb();
            HidePersistentDawnExitGlow();
            ResetCorpseRimFlickerState(restoreLight: true);

            CancelAndDisposeSequenceCts();
            UnsubscribeActivePhase();
            DisarmPhase2AmbushTrigger();
            SetExitTriggerEnabled(false);

            for (int i = 0; i < _phases.Count; i++)
            {
                IBossPhase phase = _phases[i];
                if (phase == null || (phase is UnityEngine.Object phaseObj && phaseObj == null))
                {
                    continue;
                }

                phase.AbortAndCleanup();
            }

            StopBossMusic(restoreAmbientImmediately: true);
            StopCutsceneAudioAndReleaseVoDuck(stopBossMusicImmediately: false);
            _phase2OverdriveWaitBeat = false;
            _phase2OverdriveFading = false;
            if (_skyRig != null)
            {
                _skyRig.ResetEclipseImmediate();
            }

            if (_bossHealthBarHud != null)
            {
                _bossHealthBarHud.SetVisible(false, immediate: true);
                _bossHealthBarHud.UnbindStormCharge();
                _bossHealthBarHud.ResetPhaseTheme();
                _bossHealthBarHud.Unbind();
            }

            if (_fadeOverlay != null) _fadeOverlay.ResetImmediate();
            if (_flashOverlay != null) _flashOverlay.ClearImmediate();
            if (_cinematicLetterbox != null) _cinematicLetterbox.ResetImmediate();
            if (_defeatLightningFx != null) _defeatLightningFx.ClearImmediate();
            ClearUltiDarkness();

            if (_bossTitleCanvasGroup != null)
            {
                _bossTitleCanvasGroup.alpha = 0f;
                _bossTitleCanvasGroup.blocksRaycasts = false;
                _bossTitleCanvasGroup.interactable = false;
            }

            if (_shadowBackground != null)
            {
                _shadowBackground.gameObject.SetActive(false);
            }

            if (_shadowForeground != null)
            {
                _shadowForeground.gameObject.SetActive(false);
            }

            ResetNonMenuHitStop(_hitStop);

            if (_cameraFollow != null)
            {
                _cameraFollow.SetCombatOrthoMultiplier(1f, 0f);
                _cameraFollow.EndFocusOverride(0f);
                _cameraFollow.SnapToTarget();
            }

            RestoreHudAndPlayerControlIfAlive();
        }

        private async Awaitable RunArrivalSequenceAsync(CancellationToken ct)
        {
            IsSequenceRunning = true;
            State = BossEncounterState.ArrivalCinematic;
            try
            {
                var sequence = new EnterDeathArenaSequence();
                var settings = new EnterDeathArenaSequence.Settings
                {
                    RunSession = _runSession,
                    Player = _player,
                    Bounds = _bounds,
                    CameraFollow = _cameraFollow,
                    FadeOverlay = _fadeOverlay,
                    HitStop = _hitStop,
                    VfxSpawner = _vfxSpawner,
                    ChainPrefab = _chainPrefab,
                    LandingVfx = _data != null
                        ? (_data.Vfx.SoulScatterVfx != null ? _data.Vfx.SoulScatterVfx : _data.Vfx.ScytheDeleteVfx)
                        : null,
                    ChainGrabSfx = _data != null ? _data.Audio.ChainGrabSfx : null,
                    LandingSfx = _data != null ? _data.Audio.ChainHookSfx : null,
                    SfxSource = _sfxSource,
                    DiveSpeed = _arrivalDiveSpeed,
                    WaitUnscaled = WaitUnscaled,
                    UnscaledDeltaTimeProvider = UnscaledDeltaTimeProvider
                };

                await sequence.RunAsync(settings, ct);
            }
            finally
            {
                IsSequenceRunning = false;
                if (State == BossEncounterState.ArrivalCinematic)
                {
                    State = BossEncounterState.Idle;
                }
            }
        }

        private async Awaitable RunRoomIntroSequenceAsync(CancellationToken ct)
        {
            IsSequenceRunning = true;
            State = BossEncounterState.IntroCinematic;
            bool shouldStartCombat = false;

            try
            {
                IBossPhase firstPhase = ActivePhase;
                var deathBoss = firstPhase as DeathBossController;
                Transform bossTransform = (firstPhase as Component)?.transform;

                var sequence = new EnterRoomDeathBossSequence();
                var settings = new EnterRoomDeathBossSequence.Settings
                {
                    ActivePhase = firstPhase,
                    BossTransform = bossTransform,
                    DeathBossController = deathBoss,
                    Player = _player,
                    PlayerInput = _playerInput,
                    Bounds = _bounds,
                    LeftArenaWall = _leftArenaWall,
                    RightArenaWall = _rightArenaWall,
                    LockBossDoor = LockBossDoor,
                    BossHealthBarHud = _bossHealthBarHud,
                    BossTitleCanvasGroup = _bossTitleCanvasGroup,
                    Letterbox = _cinematicLetterbox,
                    ScreenFlashOverlay = _flashOverlay,
                    CameraFollow = _cameraFollow,
                    HitStop = _hitStop,
                    ShadowBackground = _shadowBackground,
                    ShadowForeground = _shadowForeground,
                    StartBossMusic = StartBossMusic,
                    SfxSource = _sfxSource,
                    BossIntroSfx = _data != null ? _data.Audio.BossIntroSfx : null,
                    ShadowSwooshSfx = _data != null ? _data.Audio.SickleSpawnSfx : null,
                    WallCloseSfx = _data != null ? _data.Audio.ArenaWallCloseSfx : null,
                    ClearStrayProjectiles = ClearAllStrayProjectiles,
                    CanRestorePlayerHudAndControl = CanRestoreLivePlayerHudAndControl,
                    WaitUnscaled = WaitUnscaled,
                    UnscaledDeltaTimeProvider = UnscaledDeltaTimeProvider
                };

                shouldStartCombat = await sequence.RunAsync(settings, ct);
                LastIntroWasSkipped = sequence.WasSkipped;
            }
            finally
            {
                IsSequenceRunning = false;
                if (!shouldStartCombat && State == BossEncounterState.IntroCinematic)
                {
                    State = BossEncounterState.Idle;
                }
            }

            if (shouldStartCombat && !_isAborted && !ct.IsCancellationRequested)
            {
                StartEncounter();
            }
        }

        private void HandlePhaseCompleted(IBossPhase completedPhase)
        {
            if (_isAborted || _defeatStarted || _phaseTransitionInProgress)
            {
                return;
            }

            if (!ReferenceEquals(completedPhase, ActivePhase))
            {
                return;
            }

            UnsubscribeActivePhase();
            CleanupTransientPhaseState();

            int nextPhaseIndex = _currentPhaseIndex + 1;
            if (nextPhaseIndex < _phases.Count)
            {
                _phaseTransitionInProgress = true;

                if (_phaseHandoffMode == EncounterPhaseHandoffMode.FakeVictoryExitAmbush)
                {
                    _pendingCompletedPhase = completedPhase;
                    State = BossEncounterState.DefeatCinematic;
                    CancellationToken lureCt = ResetSequenceCancellationToken();
                    _activeSequenceTask = RunFakeVictoryLureTransitionAsync(completedPhase, lureCt);
                    return;
                }

                _currentPhaseIndex = nextPhaseIndex;
                State = BossEncounterState.PhaseTransition;
                IBossPhase nextPhase = _phases[_currentPhaseIndex];
                CancellationToken ct = ResetSequenceCancellationToken();
                _activeSequenceTask = RunPhaseHandoffAsync(completedPhase, nextPhase, ct);
                return;
            }

            _defeatStarted = true;
            State = BossEncounterState.DefeatCinematic;
            CancellationToken defeatCt = ResetSequenceCancellationToken();
            _activeSequenceTask = RunFinalDefeatAsync(completedPhase, defeatCt);
        }

        private async Awaitable RunFakeVictoryLureTransitionAsync(IBossPhase completedPhase, CancellationToken ct)
        {
            IsSequenceRunning = true;
            bool canceled = false;

            try
            {
                MinimapHud.SetSequenceBlocked(true);
                FadeOutBossMusic(DefeatMusicFadeOutSeconds, restoreAmbientAfterFade: false);

                if (completedPhase != null)
                {
                    await completedPhase.RunDefeatSequenceAsync(ct);
                }

                ct.ThrowIfCancellationRequested();

                StopBossMusic(restoreAmbientImmediately: false);
                RestorePostFightAmbience(immediate: false);

                if (_bossHealthBarHud != null)
                {
                    _bossHealthBarHud.SetVisible(false, immediate: false);
                    _bossHealthBarHud.Unbind();
                }

                bool phaseWasSkipped = IsPhaseDefeatSkipped(completedPhase);
                ClearUltiDarkness();
                if (_flashOverlay != null) _flashOverlay.ClearImmediate();
                if (phaseWasSkipped)
                {
                    if (_cinematicLetterbox != null) _cinematicLetterbox.ResetImmediate();
                    if (_defeatLightningFx != null) _defeatLightningFx.ClearImmediate();
                    ResetNonMenuHitStop(_hitStop);
                    if (_cameraFollow != null)
                    {
                        _cameraFollow.EndFocusOverride(0f);
                        _cameraFollow.SnapToTarget();
                    }
                }
                else
                {
                    if (_cinematicLetterbox != null) _cinematicLetterbox.SetSkipProgress(0f, visible: false);
                }

                if (!CanRestoreLivePlayerHudAndControl() || _isAborted)
                {
                    MinimapHud.SetSequenceBlocked(false);
                    return;
                }

                RestoreHudAndPlayerControlIfAlive();
                if (_player != null)
                {
                    _player.GrantBriefInvulnerability(EnterRoomDeathBossSequence.PostCutsceneGraceSeconds);
                }

                IsSequenceRunning = false;
                _phaseTransitionInProgress = false;
                State = BossEncounterState.FakeVictoryLure;
                UnlockFakeVictoryDoor();
            }
            catch (OperationCanceledException)
            {
                canceled = true;
            }
            finally
            {
                IsSequenceRunning = false;
                _phaseTransitionInProgress = false;

                if (canceled || ct.IsCancellationRequested || _isAborted)
                {
                    ClearUltiDarkness();
                    if (_flashOverlay != null) _flashOverlay.ClearImmediate();
                    if (_cinematicLetterbox != null) _cinematicLetterbox.ResetImmediate();
                    if (_defeatLightningFx != null) _defeatLightningFx.ClearImmediate();
                    ResetNonMenuHitStop(_hitStop);
                    if (_cameraFollow != null)
                    {
                        _cameraFollow.EndFocusOverride(0f);
                        _cameraFollow.SnapToTarget();
                    }

                    RestoreHudAndPlayerControlIfAlive();
                }
            }
        }

        private void TriggerFakeVictoryAmbush()
        {
            if (_isAborted || _defeatStarted || _phaseTransitionInProgress ||
                State != BossEncounterState.FakeVictoryLure ||
                BossUnscaledWait.IsMenuPaused(_hitStop))
            {
                return;
            }

            int nextPhaseIndex = _currentPhaseIndex + 1;
            if (nextPhaseIndex >= _phases.Count)
            {
                return;
            }

            _player?.EnterTransitionLock();

            if (_player != null)
            {
                float maxSafeX = _bounds != null
                    ? Mathf.Min(AmbushHeroClampMaxX, _bounds.ArenaRightX - 1.15f)
                    : AmbushHeroClampMaxX;
                Vector3 pos = _player.transform.position;
                if (pos.x > maxSafeX)
                {
                    _player.TeleportTo(new Vector2(maxSafeX, pos.y), 0);
                }
                else
                {
                    Physics2D.SyncTransforms();
                }
            }

            TryCollectVitalityRemnant();
            HideVitalityRemnantOrb();
            ResetCorpseRimFlickerState(restoreLight: true);
            DisarmPhase2AmbushTrigger();
            IsFakeVictoryDoorUnlocked = false;
            IsExitUnlocked = false;
            SetExitTriggerEnabled(false);

            _leftArenaWall?.Close(animate: true, playSfx: false);
            _rightArenaWall?.Close(animate: true, playSfx: false);
            LockBossDoor();

            State = BossEncounterState.Phase2Awakening;
            _phaseTransitionInProgress = true;
            _currentPhaseIndex = nextPhaseIndex;
            IBossPhase completedPhase = _pendingCompletedPhase;
            _pendingCompletedPhase = null;
            IBossPhase nextPhase = _phases[_currentPhaseIndex];

            CancellationToken ct = ResetSequenceCancellationToken();
            _activeSequenceTask = RunPhaseHandoffAsync(completedPhase, nextPhase, ct);
        }

        private async Awaitable RunPhaseHandoffAsync(IBossPhase completedPhase, IBossPhase nextPhase, CancellationToken ct)
        {
            IsSequenceRunning = true;
            try
            {
                MinimapHud.SetSequenceBlocked(true);

                bool ranDefaultPhase2Awakening = false;
                if (PhaseTransitionSequence != null)
                {
                    await PhaseTransitionSequence(completedPhase, nextPhase, ct);
                }
                else if (_phaseHandoffMode == EncounterPhaseHandoffMode.FakeVictoryExitAmbush &&
                         nextPhase is DeathPhase2Controller phase2Controller)
                {
                    ranDefaultPhase2Awakening = true;
                    bool completed = await RunDefaultPhase2AwakeningAsync(completedPhase, phase2Controller, ct);
                    if (!completed)
                    {
                        return;
                    }
                }

                ct.ThrowIfCancellationRequested();

                if (!ranDefaultPhase2Awakening)
                {
                    nextPhase.PrepareForIntro();
                }

                SubscribeActivePhase(nextPhase);

                if (_bossHealthBarHud != null)
                {
                    if (!ReferenceEquals(_bossHealthBarHud.BoundHealth, nextPhase.Health) ||
                        !string.Equals(_bossHealthBarHud.DisplayName, nextPhase.DisplayName, StringComparison.Ordinal))
                    {
                        _bossHealthBarHud.Bind(nextPhase.Health, nextPhase.DisplayName);
                    }

                    if (!_bossHealthBarHud.IsVisible)
                    {
                        _bossHealthBarHud.SetVisible(true, immediate: false);
                    }
                }

                nextPhase.BeginCombat();
                State = BossEncounterState.Fighting;
                PhaseHandedOff?.Invoke(completedPhase, nextPhase);
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                _phaseTransitionInProgress = false;
                IsSequenceRunning = false;
                MinimapHud.SetSequenceBlocked(false);
            }
        }

        private async Awaitable RunFinalDefeatAsync(IBossPhase finalPhase, CancellationToken ct)
        {
            IsSequenceRunning = true;
            bool canceled = false;

            try
            {
                MinimapHud.SetSequenceBlocked(true);

                // Fade boss music out smoothly BEFORE defeat SFX (rtc_death_die1/2, lightning, jingle_boss_win) play!
                FadeOutBossMusic(DefeatMusicFadeOutSeconds, restoreAmbientAfterFade: false);

                if (finalPhase != null)
                {
                    if (finalPhase is DeathPhase2Controller phase2Final && phase2Final.TrueDefeatState != null)
                    {
                        if (phase2Final.Context != null && _defeatLightningFx != null && phase2Final.Context.DefeatLightningFx == null)
                        {
                            phase2Final.Context.DefeatLightningFx = _defeatLightningFx;
                        }

                        phase2Final.TrueDefeatState.PlayVo = PlayVoWithDuckAndCaption;
                        phase2Final.TrueDefeatState.UnlockTrueVictoryExit = UnlockTrueVictoryExit;
                        phase2Final.TrueDefeatState.StopCutsceneAudioAndVo = StopCutsceneAudioAndReleaseVoDuck;
                        phase2Final.TrueDefeatState.ClearStrayProjectiles = ClearAllStrayProjectiles;
                        phase2Final.TrueDefeatState.SetStormAmbienceLevel = FadeArenaAmbience;
                        phase2Final.TrueDefeatState.FadeOutStormAmbience = FadeOutStormAmbienceForTrueDefeat;
                        phase2Final.TrueDefeatState.RestoreCalmDawnAmbience = RestoreCalmDawnAmbience;
                        phase2Final.TrueDefeatState.CanRestorePlayerHudAndControl = CanRestoreLivePlayerHudAndControl;
                    }

                    await finalPhase.RunDefeatSequenceAsync(ct);
                }

                ct.ThrowIfCancellationRequested();

                if (!_isAborted && finalPhase is DeathPhase2Controller)
                {
                    ShowPersistentDawnExitGlow();
                }

                bool alreadyRestoredDawn = finalPhase is DeathPhase2Controller p2Done &&
                                           p2Done.TrueDefeatState != null &&
                                           p2Done.TrueDefeatState.RestoredDawnAmbience;
                if (alreadyRestoredDawn)
                {
                    FadeOutBossMusic(StopMusicFadeOutSeconds, restoreAmbientAfterFade: false);
                }
                else
                {
                    StopBossMusic(restoreAmbientImmediately: false);
                    RestorePostFightAmbience(immediate: false);
                }
                bool phasePlayedWinJingle = IsPhaseWinJinglePlayed(finalPhase);
                if (!phasePlayedWinJingle)
                {
                    PlayVictoryJingle();
                    LastVictoryJinglePlayedByController = true;
                }
                else
                {
                    LastVictoryJinglePlayedByController = false;
                }

                if (_bossHealthBarHud != null)
                {
                    _bossHealthBarHud.SetVisible(false, immediate: false);
                    _bossHealthBarHud.ResetPhaseTheme();
                    _bossHealthBarHud.Unbind();
                }

                // NEVER call RunSession.CompleteRun() here; unlock BossDoor & DAExit so Player exits cleanly.
                UnlockExit();
                IsEncounterCompleted = true;
                State = BossEncounterState.Completed;
                EncounterCompletedEvent?.Invoke();
            }
            catch (OperationCanceledException)
            {
                canceled = true;
            }
            finally
            {
                bool phaseWasSkipped = IsPhaseDefeatSkipped(finalPhase);
                bool snapImmediately = canceled || ct.IsCancellationRequested || phaseWasSkipped;

                IsSequenceRunning = false;
                ClearUltiDarkness();
                if (_flashOverlay != null) _flashOverlay.ClearImmediate();

                if (snapImmediately)
                {
                    if (_cinematicLetterbox != null) _cinematicLetterbox.ResetImmediate();
                    if (_defeatLightningFx != null) _defeatLightningFx.ClearImmediate();
                    ResetNonMenuHitStop(_hitStop);

                    if (_cameraFollow != null)
                    {
                        _cameraFollow.SetCombatOrthoMultiplier(1f, 0f);
                        _cameraFollow.EndFocusOverride(0f);
                        _cameraFollow.SnapToTarget();
                    }
                }
                else
                {
                    // Preserve Beat 7's 1.5s 0.35x slow-mo decay and smooth 1.0s camera glide back to the victorious Hero
                    if (_cinematicLetterbox != null) _cinematicLetterbox.SetSkipProgress(0f, visible: false);
                }

                RestoreHudAndPlayerControlIfAlive();

                if (!canceled && !ct.IsCancellationRequested &&
                    _player != null &&
                    CanRestoreLivePlayerHudAndControl())
                {
                    _player.GrantBriefInvulnerability(EnterRoomDeathBossSequence.PostCutsceneGraceSeconds);
                }
            }
        }

        private void CleanupTransientPhaseState()
        {
            ClearUltiDarkness();
            if (_flashOverlay != null) _flashOverlay.ClearImmediate();
            ResetNonMenuHitStop(_hitStop);

            if (_cameraFollow != null)
            {
                _cameraFollow.EndFocusOverride(0f);
                _cameraFollow.SnapToTarget();
            }

            RestoreHudAndPlayerControlIfAlive(onlyIfForcedLock: true, unblockMinimap: false);
        }

        private void HideBossForPreIntroIfNeeded()
        {
            if (!Application.isPlaying || _encounterStarted || _phases.Count == 0)
            {
                return;
            }

            if (_phases[0] is DeathBossController deathBoss)
            {
                deathBoss.HideForPreIntroSuspense();
            }
        }

        private void ResetBackdropRendererImmediate()
        {
            if (_ultiDarknessBackdrop != null)
            {
                Color c = _ultiDarknessBackdrop.color;
                c.a = 0f;
                _ultiDarknessBackdrop.color = c;
                _ultiDarknessBackdrop.enabled = false;
            }

            if (_ultiEdgeVignette != null)
            {
                _ultiEdgeVignette.alpha = 0f;
                _ultiEdgeVignette.blocksRaycasts = false;
                _ultiEdgeVignette.interactable = false;
            }
        }

        private void LockExitAndBossDoor()
        {
            IsExitUnlocked = false;
            IsFakeVictoryDoorUnlocked = false;
            IsVitalityRemnantAvailable = false;
            VitalityRemnantCollected = false;
            HideVitalityRemnantOrb();
            HidePersistentDawnExitGlow();
            ResetCorpseRimFlickerState(restoreLight: true);
            DisarmPhase2AmbushTrigger();
            LockBossDoor();
            SetExitTriggerEnabled(false);
        }

        private void SetExitTriggerEnabled(bool enabled)
        {
            if (_exitTrigger != null)
            {
                Collider2D exitCol = _exitTrigger.GetComponent<Collider2D>();
                if (exitCol != null)
                {
                    exitCol.enabled = enabled;
                }
            }
        }

        private Collider2D ResolveAmbushTrigger() =>
            _phase2AmbushTrigger != null
                ? _phase2AmbushTrigger
                : (_bounds != null ? _bounds.Phase2AmbushTrigger : null);

        private void DisarmPhase2AmbushTrigger()
        {
            Collider2D ambush = ResolveAmbushTrigger();
            if (ambush != null)
            {
                ambush.enabled = false;
            }
        }

        private float ResolveFallbackAmbushMinX() =>
            _bounds != null ? _bounds.ArenaRightX - 2.25f : DefaultAmbushFallbackMinX;

        private bool IsPlayerInPhase2AmbushZone()
        {
            if (_player == null || (_player.Health != null && !_player.Health.IsAlive))
            {
                return false;
            }

            float playerX = _player.transform.position.x;
            Collider2D playerCol = GetCachedPlayerCollider();
            Collider2D ambush = ResolveAmbushTrigger();

            if (ambush != null && ambush.enabled && ambush.gameObject.activeInHierarchy)
            {
                Bounds ambushBounds = ColliderBoundsUtility.GetWorldBounds(ambush);
                if (playerCol != null)
                {
                    Bounds playerBounds = ColliderBoundsUtility.GetWorldBounds(playerCol);
                    if (playerBounds.max.x >= ambushBounds.min.x && playerBounds.min.x <= ambushBounds.max.x &&
                        playerBounds.max.y >= ambushBounds.min.y && playerBounds.min.y <= ambushBounds.max.y)
                    {
                        return true;
                    }
                }
                else if (ambushBounds.Contains(_player.transform.position))
                {
                    return true;
                }

                float ambushMinX = ambushBounds.size.x > 0.01f ? ambushBounds.min.x : ResolveFallbackAmbushMinX();
                return playerX >= ambushMinX;
            }

            return playerX >= ResolveFallbackAmbushMinX();
        }

        private static bool IsPhaseWinJinglePlayed(IBossPhase phase)
        {
            if (phase is IBossDefeatSequenceInfo info && info.PlayedWinJingle)
            {
                return true;
            }

            return phase is DeathBossController deathBoss &&
                   deathBoss.DefeatState != null &&
                   deathBoss.DefeatState.PlayedWinJingle;
        }

        private static bool IsPhaseDefeatSkipped(IBossPhase phase)
        {
            if (phase is IBossDefeatSequenceInfo info && info.WasSkipped)
            {
                return true;
            }

            return phase is DeathBossController finishedBoss &&
                   finishedBoss.DefeatState != null &&
                   finishedBoss.DefeatState.WasSkipped;
        }

        private void StartBossMusic(bool skipIntro)
        {
            _bossMusicPlaying = true;
            _waitingForLoopTransition = false;
            _isFadingMusic = false;
            _restoreAmbientAfterMusicFade = false;

            AudioClip introClip = _data != null ? _data.Audio.ArenaIntroMusic : null;
            AudioClip loopClip = _data != null ? _data.Audio.ArenaLoopMusic : null;

            if (introClip == null && loopClip == null)
            {
                return;
            }

            CombatAudioHub.FadeAmbient(0f, 0.5f);
            FadeArenaAmbience(0f, 0.5f);

            if (!Application.isPlaying)
            {
                return;
            }

            if (_musicIntroSource != null)
            {
                _musicIntroSource.volume = _musicIntroBaseVolume;
            }

            if (_musicLoopSource != null)
            {
                _musicLoopSource.volume = _musicLoopBaseVolume;
            }

            if (!skipIntro && introClip != null && _musicIntroSource != null)
            {
                _musicIntroSource.Stop();
                _musicIntroSource.clip = introClip;
                _musicIntroSource.loop = false;

                if (loopClip != null && _musicLoopSource != null && introClip.samples > 0 && introClip.frequency > 0)
                {
                    _musicLoopSource.Stop();
                    _musicLoopSource.clip = loopClip;
                    _musicLoopSource.loop = true;

                    // Double-schedule both sources on the exact hardware DSP clock for a sample-accurate seam.
                    double startDsp = AudioSettings.dspTime + MusicDspScheduleLeadSeconds;
                    double introDurationSeconds = (double)introClip.samples / introClip.frequency;
                    _musicIntroSource.PlayScheduled(startDsp);
                    _musicLoopSource.PlayScheduled(startDsp + introDurationSeconds);
                    _waitingForLoopTransition = false;
                }
                else
                {
                    _musicIntroSource.Play();
                    _waitingForLoopTransition = loopClip != null;
                }
            }
            else if (loopClip != null)
            {
                AudioSource target = _musicLoopSource != null ? _musicLoopSource : _musicIntroSource;
                if (target != null)
                {
                    target.Stop();
                    target.clip = loopClip;
                    target.loop = true;
                    target.Play();
                }
            }
        }

        private void UpdateMusicLoopTransition()
        {
            if (!_waitingForLoopTransition || _musicIntroSource == null || _musicIntroSource.isPlaying)
            {
                return;
            }

            _waitingForLoopTransition = false;
            AudioClip loopClip = _data != null ? _data.Audio.ArenaLoopMusic : null;
            if (loopClip != null && Application.isPlaying)
            {
                _musicIntroSource.clip = loopClip;
                _musicIntroSource.loop = true;
                _musicIntroSource.volume = _musicIntroBaseVolume;
                _musicIntroSource.Play();
            }
        }

        private void StopBossMusic(bool restoreAmbientImmediately)
        {
            _bossMusicPlaying = false;
            _waitingForLoopTransition = false;
            _phase2OverdriveWaitBeat = false;
            _phase2OverdriveFading = false;

            if (restoreAmbientImmediately)
            {
                _isFadingMusic = false;
                _restoreAmbientAfterMusicFade = false;

                if (_musicIntroSource != null)
                {
                    if (_musicIntroSource.isPlaying)
                    {
                        _musicIntroSource.Stop();
                    }

                    _musicIntroSource.volume = _musicIntroBaseVolume;
                }

                if (_musicLoopSource != null)
                {
                    if (_musicLoopSource.isPlaying)
                    {
                        _musicLoopSource.Stop();
                    }

                    _musicLoopSource.volume = _musicLoopBaseVolume;
                }

                if (_musicOverdriveSource != null)
                {
                    if (_musicOverdriveSource.isPlaying)
                    {
                        _musicOverdriveSource.Stop();
                    }

                    _musicOverdriveSource.volume = _musicOverdriveBaseVolume;
                }

                RestorePostFightAmbience(immediate: true);
                return;
            }

            FadeOutBossMusic(StopMusicFadeOutSeconds, restoreAmbientAfterFade: true);
        }

        public void StopCutsceneAudioAndReleaseVoDuck(bool stopBossMusicImmediately = false)
        {
            _voPausedByMenu = false;
            _sfxPausedByMenu = false;

            if (_voSource != null)
            {
                _voSource.Stop();
            }

            if (_sfxSource != null)
            {
                _sfxSource.Stop();
            }

            _voHoldRemaining = 0f;
            _voDuckNormalized = 0f;
            AudioSettingsService.SetVoDuckNormalized(0f);
            AudioSettingsService.ClearHdrDuckImmediate();

            if (stopBossMusicImmediately)
            {
                StopBossMusicSourcesImmediate();
            }
        }

        public void ClearAllStrayProjectiles()
        {
            _player?.Context?.Bow?.ResetShots();
            for (int i = 0; i < _phases.Count; i++)
            {
                IBossPhase phase = _phases[i];
                if (phase == null || (phase is UnityEngine.Object phaseObj && phaseObj == null))
                {
                    continue;
                }

                if (phase is DeathBossController p1 && p1.Context != null)
                {
                    p1.Context.DestroyAllSubEntities();
                    p1.Context.Souls?.ClearAll();
                }
                else if (phase is DeathPhase2Controller p2)
                {
                    p2.CrossRendState?.CancelReturnRibbon();
                    p2.Context?.Pools?.ReturnAllToPool();
                }
            }

            BossDamagePopup.ClearAllActive();
            ClearStrayProjectilesCallback?.Invoke();
        }

        public void PreloadPhase2MusicClips()
        {
            if (_phase2Data == null)
            {
                return;
            }

            PreloadClipIfUnloaded(_phase2Data.Audio.EclipseIntroMusic);
            PreloadClipIfUnloaded(_phase2Data.Audio.EclipseLoopMusic);
            PreloadClipIfUnloaded(_phase2Data.Audio.OverdriveStemMusic);
        }

        private static void PreloadClipIfUnloaded(AudioClip clip)
        {
            if (clip != null && clip.loadState == AudioDataLoadState.Unloaded)
            {
                clip.LoadAudioData();
            }
        }

        private static bool IsClipStreamingOrLoading(AudioClip clip)
        {
            return clip != null &&
                   (clip.loadType == AudioClipLoadType.Streaming ||
                    clip.loadState == AudioDataLoadState.Loading ||
                    clip.loadState == AudioDataLoadState.Unloaded);
        }

        private void StopBossMusicSourcesImmediate()
        {
            _bossMusicPlaying = false;
            _waitingForLoopTransition = false;
            _isFadingMusic = false;
            _restoreAmbientAfterMusicFade = false;
            _phase2OverdriveWaitBeat = false;
            _phase2OverdriveFading = false;

            if (_musicIntroSource != null)
            {
                if (_musicIntroSource.isPlaying) _musicIntroSource.Stop();
                _musicIntroSource.volume = _musicIntroBaseVolume;
            }

            if (_musicLoopSource != null)
            {
                if (_musicLoopSource.isPlaying) _musicLoopSource.Stop();
                _musicLoopSource.volume = _musicLoopBaseVolume;
            }

            if (_musicOverdriveSource != null)
            {
                if (_musicOverdriveSource.isPlaying) _musicOverdriveSource.Stop();
                _musicOverdriveSource.volume = _musicOverdriveBaseVolume;
            }
        }

        public void StartPhase2Music(bool skipIntro)
        {
            _bossMusicPlaying = true;
            _waitingForLoopTransition = false;
            _isFadingMusic = false;
            _restoreAmbientAfterMusicFade = false;
            _phase2OverdriveWaitBeat = false;
            _phase2OverdriveFading = false;
            _phase2OverdriveFadeElapsed = 0f;

            AudioClip introClip = _phase2Data != null ? _phase2Data.Audio.EclipseIntroMusic : null;
            AudioClip loopClip = _phase2Data != null ? _phase2Data.Audio.EclipseLoopMusic : null;
            AudioClip overdriveClip = _phase2Data != null ? _phase2Data.Audio.OverdriveStemMusic : null;

            if (introClip == null && loopClip == null)
            {
                return;
            }

            PreloadPhase2MusicClips();
            CombatAudioHub.FadeAmbient(0f, 0.25f);
            AudioClip stormAmbience = _phase2Data != null ? _phase2Data.Audio.EclipseStormAmbience : null;
            if (_arenaAmbienceSource != null && (stormAmbience == null || _arenaAmbienceSource.clip != stormAmbience))
            {
                FadeArenaAmbience(0.25f, 0.45f);
            }

            if (!Application.isPlaying)
            {
                _phase2LoopStartDsp = 0.0;
                return;
            }

            if (_musicIntroSource != null) _musicIntroSource.volume = _musicIntroBaseVolume;
            if (_musicLoopSource != null) _musicLoopSource.volume = _musicLoopBaseVolume;
            if (_musicOverdriveSource != null) _musicOverdriveSource.volume = 0f;

            double preloadedLead = _phase2Data != null
                ? Mathf.Max(0f, _phase2Data.Audio.Phase2IntroDspScheduleLeadSeconds)
                : DefaultPhase2IntroDspLeadSeconds;

            double nowDsp = AudioSettings.dspTime;
            if (!skipIntro && introClip != null && _musicIntroSource != null && introClip.samples > 0 && introClip.frequency > 0)
            {
                bool anyStreamingOrLoading =
                    IsClipStreamingOrLoading(introClip) ||
                    IsClipStreamingOrLoading(loopClip) ||
                    IsClipStreamingOrLoading(overdriveClip);
                double scheduleLead = anyStreamingOrLoading ? StreamingSkipIntroDspScheduleLeadSeconds : preloadedLead;
                double tIntroStart = nowDsp + scheduleLead;
                double introDuration = (double)introClip.samples / introClip.frequency;
                _phase2LoopStartDsp = tIntroStart + introDuration;

                _musicIntroSource.Stop();
                _musicIntroSource.clip = introClip;
                _musicIntroSource.loop = false;
                _musicIntroSource.PlayScheduled(tIntroStart);

                SchedulePhase2LoopAndStem(loopClip, overdriveClip, _phase2LoopStartDsp);
            }
            else
            {
                if (_musicIntroSource != null)
                {
                    _musicIntroSource.Stop();
                    _musicIntroSource.clip = null;
                }

                bool anyStreamingOrLoading =
                    IsClipStreamingOrLoading(loopClip) ||
                    IsClipStreamingOrLoading(overdriveClip);
                double scheduleLead = anyStreamingOrLoading ? StreamingSkipIntroDspScheduleLeadSeconds : preloadedLead;
                _phase2LoopStartDsp = nowDsp + scheduleLead;
                SchedulePhase2LoopAndStem(loopClip, overdriveClip, _phase2LoopStartDsp);
            }
        }

        public void TriggerPhase2OverdriveStem()
        {
            if (!_bossMusicPlaying || _musicOverdriveSource == null || _musicOverdriveSource.clip == null)
            {
                return;
            }

            double barSeconds = _phase2Data != null && _phase2Data.Audio.OverdriveQuantizeBarSeconds > 0.1f
                ? _phase2Data.Audio.OverdriveQuantizeBarSeconds
                : DefaultPhase2OverdriveBarSeconds;
            double halfBarSeconds = barSeconds * 0.5;
            double nowDsp = AudioSettings.dspTime;
            if (nowDsp < _phase2LoopStartDsp)
            {
                _phase2OverdriveFadeStartDsp = _phase2LoopStartDsp;
            }
            else
            {
                double elapsedLoop = nowDsp - _phase2LoopStartDsp;
                double mod = elapsedLoop % barSeconds;
                double nextBarOffset = mod > 1e-4 ? barSeconds - mod : 0.0;
                if (nextBarOffset > OverdriveHalfBarFallbackThresholdSeconds)
                {
                    double halfMod = elapsedLoop % halfBarSeconds;
                    nextBarOffset = halfMod > 1e-4 ? halfBarSeconds - halfMod : 0.0;
                }

                _phase2OverdriveFadeStartDsp = nowDsp + nextBarOffset;
            }

            _phase2OverdriveWaitBeat = true;
            _phase2OverdriveFading = false;
            _phase2OverdriveFadeElapsed = 0f;
        }

        public void PlayVoWithDuckAndCaption(AudioClip clip, string captionKey, string captionText)
        {
            if (clip != null && _voSource != null && _voSource.isActiveAndEnabled)
            {
                _voSource.PlayOneShot(clip, 1f);
                _voHoldRemaining = Mathf.Max(_voHoldRemaining, clip.length);
            }
            else if (clip != null)
            {
                _voHoldRemaining = Mathf.Max(_voHoldRemaining, clip.length);
            }

            if (!string.IsNullOrEmpty(captionKey) && !string.IsNullOrEmpty(captionText))
            {
                AudioSettingsService.EmitCaption(captionKey, captionText, AudioBus.Vo, AudioPriority.Critical);
            }
        }

        public void TickAudioFades(float unscaledDt)
        {
            if (unscaledDt <= 0f)
            {
                return;
            }

            TickVoDuck(unscaledDt);
            TickPhase2OverdriveStem(unscaledDt);

            if (_isFadingMusic)
            {
                _musicFadeElapsed += unscaledDt;
                float t = _musicFadeDuration > 0f ? Mathf.Clamp01(_musicFadeElapsed / _musicFadeDuration) : 1f;
                float scale = 1f - t;

                if (_musicIntroSource != null)
                {
                    _musicIntroSource.volume = _musicFadeStartIntroVol * scale;
                }

                if (_musicLoopSource != null)
                {
                    _musicLoopSource.volume = _musicFadeStartLoopVol * scale;
                }

                if (_musicOverdriveSource != null)
                {
                    _musicOverdriveSource.volume = _musicFadeStartOverdriveVol * scale;
                }

                if (t >= 1f)
                {
                    _isFadingMusic = false;
                    if (_musicIntroSource != null)
                    {
                        if (_musicIntroSource.isPlaying)
                        {
                            _musicIntroSource.Stop();
                        }

                        _musicIntroSource.volume = _musicIntroBaseVolume;
                    }

                    if (_musicLoopSource != null)
                    {
                        if (_musicLoopSource.isPlaying)
                        {
                            _musicLoopSource.Stop();
                        }

                        _musicLoopSource.volume = _musicLoopBaseVolume;
                    }

                    if (_musicOverdriveSource != null)
                    {
                        if (_musicOverdriveSource.isPlaying)
                        {
                            _musicOverdriveSource.Stop();
                        }

                        _musicOverdriveSource.volume = _musicOverdriveBaseVolume;
                    }

                    if (_restoreAmbientAfterMusicFade)
                    {
                        _restoreAmbientAfterMusicFade = false;
                        RestorePostFightAmbience(immediate: false);
                    }
                }
            }

            if (_isFadingAmbience && _arenaAmbienceSource != null)
            {
                _ambienceFadeElapsed += unscaledDt;
                float t = _ambienceFadeDuration > 0f ? Mathf.Clamp01(_ambienceFadeElapsed / _ambienceFadeDuration) : 1f;
                _arenaAmbienceSource.volume = Mathf.Lerp(_ambienceFadeStart, _ambienceFadeTarget, t);
                if (t >= 1f)
                {
                    _isFadingAmbience = false;
                }
            }
        }

        private void FadeOutBossMusic(float durationSeconds, bool restoreAmbientAfterFade)
        {
            bool anyActive = _bossMusicPlaying ||
                (_musicIntroSource != null && (_musicIntroSource.isPlaying || _musicIntroSource.volume > 0.001f)) ||
                (_musicLoopSource != null && (_musicLoopSource.isPlaying || _musicLoopSource.volume > 0.001f)) ||
                (_musicOverdriveSource != null && (_musicOverdriveSource.isPlaying || _musicOverdriveSource.volume > 0.001f));

            _bossMusicPlaying = false;
            _waitingForLoopTransition = false;
            _phase2OverdriveWaitBeat = false;
            _phase2OverdriveFading = false;

            if (!anyActive || durationSeconds <= 0f)
            {
                _isFadingMusic = false;
                if (_musicIntroSource != null && _musicIntroSource.isPlaying)
                {
                    _musicIntroSource.Stop();
                }

                if (_musicLoopSource != null && _musicLoopSource.isPlaying)
                {
                    _musicLoopSource.Stop();
                }

                if (_musicOverdriveSource != null && _musicOverdriveSource.isPlaying)
                {
                    _musicOverdriveSource.Stop();
                }

                if (restoreAmbientAfterFade)
                {
                    RestorePostFightAmbience(immediate: false);
                }

                return;
            }

            if (_isFadingMusic)
            {
                _restoreAmbientAfterMusicFade |= restoreAmbientAfterFade;
                return;
            }

            _musicFadeStartIntroVol = _musicIntroSource != null ? _musicIntroSource.volume : 0f;
            _musicFadeStartLoopVol = _musicLoopSource != null ? _musicLoopSource.volume : 0f;
            _musicFadeStartOverdriveVol = _musicOverdriveSource != null ? _musicOverdriveSource.volume : 0f;
            _musicFadeDuration = Mathf.Max(0.05f, durationSeconds);
            _musicFadeElapsed = 0f;
            _restoreAmbientAfterMusicFade = restoreAmbientAfterFade;
            _isFadingMusic = true;
        }

        private void FadeArenaAmbience(float targetNormalized, float durationSeconds)
        {
            if (_arenaAmbienceSource == null)
            {
                return;
            }

            float targetVol = _arenaAmbienceBaseVolume * Mathf.Clamp01(targetNormalized);
            if (durationSeconds <= 0f)
            {
                _isFadingAmbience = false;
                _arenaAmbienceSource.volume = targetVol;
                return;
            }

            _ambienceFadeStart = _arenaAmbienceSource.volume;
            _ambienceFadeTarget = targetVol;
            _ambienceFadeDuration = durationSeconds;
            _ambienceFadeElapsed = 0f;
            _isFadingAmbience = true;
        }

        public void SwapArenaAmbience(AudioClip clip, float targetNormalized, float durationSeconds)
        {
            if (_arenaAmbienceSource == null)
            {
                return;
            }

            if (_baseArenaAmbienceClip == null && _arenaAmbienceSource.clip != null)
            {
                _baseArenaAmbienceClip = _arenaAmbienceSource.clip;
            }

            if (clip != null && _arenaAmbienceSource.clip != clip)
            {
                _arenaAmbienceSource.Stop();
                _arenaAmbienceSource.clip = clip;
                _arenaAmbienceSource.loop = true;
                if (Application.isPlaying)
                {
                    _arenaAmbienceSource.volume = 0f;
                    _arenaAmbienceSource.Play();
                }
            }

            FadeArenaAmbience(targetNormalized, durationSeconds);
        }

        public void RestoreCalmDawnAmbience(float durationSeconds)
        {
            float clamped = Mathf.Max(0f, durationSeconds);
            if (_arenaAmbienceSource != null)
            {
                CombatAudioHub.SetAmbientMultiplier(0f);
                if (_baseArenaAmbienceClip != null && _arenaAmbienceSource.clip != _baseArenaAmbienceClip)
                {
                    SwapArenaAmbience(_baseArenaAmbienceClip, 1f, clamped);
                }
                else
                {
                    FadeArenaAmbience(1f, clamped);
                }

                return;
            }

            if (clamped <= 0f)
            {
                CombatAudioHub.SetAmbientMultiplier(1f);
            }
            else
            {
                CombatAudioHub.FadeAmbient(1f, clamped);
            }
        }

        private void FadeOutStormAmbienceForTrueDefeat(float durationSeconds)
        {
            FadeArenaAmbience(0f, Mathf.Max(0f, durationSeconds));
        }

        private void RestorePostFightAmbience(bool immediate)
        {
            RestoreCalmDawnAmbience(immediate ? 0f : 0.85f);
        }

        private void ResolveAndCacheAudioSources()
        {
            if (_arenaAmbienceSource == null)
            {
                Transform ambTr = transform.Find("ArenaAmbienceSource");
                if (ambTr != null)
                {
                    ambTr.TryGetComponent(out _arenaAmbienceSource);
                }
            }

            if (_arenaAmbienceSource != null && _baseArenaAmbienceClip == null && _arenaAmbienceSource.clip != null)
            {
                _baseArenaAmbienceClip = _arenaAmbienceSource.clip;
            }

            if (_musicIntroSource != null && _musicIntroSource.volume > 0.001f)
            {
                _musicIntroBaseVolume = _musicIntroSource.volume;
            }

            if (_musicLoopSource != null && _musicLoopSource.volume > 0.001f)
            {
                _musicLoopBaseVolume = _musicLoopSource.volume;
            }

            if (_musicOverdriveSource != null && _musicOverdriveSource.volume > 0.001f)
            {
                _musicOverdriveBaseVolume = _musicOverdriveSource.volume;
            }

            if (_arenaAmbienceSource != null && _arenaAmbienceSource.volume > 0.001f)
            {
                _arenaAmbienceBaseVolume = _arenaAmbienceSource.volume;
            }
        }

        private void PlayVictoryJingle()
        {
            AudioClip jingle = _data != null ? _data.Audio.BossWinJingleSfx : null;
            if (jingle != null && _sfxSource != null && _sfxSource.isActiveAndEnabled)
            {
                _sfxSource.PlayOneShot(jingle, 1f);
            }
            else
            {
                CombatAudioHub.Play(SfxId.SwitchDoorOpen, 0.85f);
            }
        }

        private bool IsPlayerInsideRoomDeathTrigger()
        {
            if (_bounds == null || _bounds.RoomDeathTrigger == null || _player == null)
            {
                return false;
            }

            Collider2D trigger = _bounds.RoomDeathTrigger;
            if (!trigger.enabled || !trigger.gameObject.activeInHierarchy)
            {
                return false;
            }

            Collider2D playerCol = GetCachedPlayerCollider();
            if (playerCol != null)
            {
                return trigger.bounds.Intersects(playerCol.bounds);
            }

            return trigger.bounds.Contains(_player.transform.position);
        }

        private Collider2D GetCachedPlayerCollider()
        {
            if (_player == null)
            {
                _cachedPlayerCollider = null;
                return null;
            }

            if (_cachedPlayerCollider == null || _cachedPlayerCollider.gameObject != _player.gameObject)
            {
                _cachedPlayerCollider = _player.GetComponent<Collider2D>();
            }

            return _cachedPlayerCollider;
        }

        private void RebuildPhasesFromSerialized()
        {
            _phases.Clear();
            if (_phaseBehaviours == null)
            {
                return;
            }

            for (int i = 0; i < _phaseBehaviours.Length; i++)
            {
                if (_phaseBehaviours[i] is IBossPhase phase)
                {
                    _phases.Add(phase);
                }
            }
        }

        private void ResolvePlayerInput()
        {
            if (_playerInput == null && _player != null)
            {
                _playerInput = _player.GetComponent<PlayerInputReader>();
            }
        }

        private void SubscribeActivePhase(IBossPhase phase)
        {
            UnsubscribeActivePhase();
            if (phase == null)
            {
                return;
            }

            _subscribedPhase = phase;
            _subscribedPhase.PhaseCompleted += HandlePhaseCompleted;

            if (phase is DeathPhase2Controller phase2 && phase2.Context != null)
            {
                _subscribedPhase2 = phase2;
                _subscribedPhase2.Context.OnOverdriveEntered += HandlePhase2OverdriveEntered;
                _subscribedPhase2.Context.PlayVo = PlayVoWithDuckAndCaption;
                _subscribedPhase2.Context.BossTitleCanvasGroup = _bossTitleCanvasGroup;
                _bossHealthBarHud?.BindStormCharge(_subscribedPhase2.Context);
                _distantStormTimer = UnityEngine.Random.Range(DistantStormMin2ASeconds * 0.7f, DistantStormMax2ASeconds * 0.7f);
            }
        }

        private void UnsubscribeActivePhase()
        {
            if (_subscribedPhase2 != null && _subscribedPhase2.Context != null)
            {
                _subscribedPhase2.Context.OnOverdriveEntered -= HandlePhase2OverdriveEntered;
                _subscribedPhase2.Context.PlayVo = null;
                _subscribedPhase2.Context.BossTitleCanvasGroup = null;
            }

            _bossHealthBarHud?.UnbindStormCharge();
            _subscribedPhase2 = null;
            _distantStormTimer = 0f;

            if (_subscribedPhase != null)
            {
                _subscribedPhase.PhaseCompleted -= HandlePhaseCompleted;
                _subscribedPhase = null;
            }
        }

        private void HandlePhase2OverdriveEntered()
        {
            TriggerPhase2OverdriveStem();
            if (_phase2Data != null && _phase2Data.Audio.EclipseStormAmbience != null)
            {
                SwapArenaAmbience(_phase2Data.Audio.EclipseStormAmbience, 0.40f, 1.2f);
            }
            else
            {
                FadeArenaAmbience(0.40f, 1.2f);
            }
        }

        private async Awaitable<bool> RunDefaultPhase2AwakeningAsync(
            IBossPhase completedPhase,
            DeathPhase2Controller phase2Controller,
            CancellationToken ct)
        {
            var sequence = new Phase2AwakeningSequence();
            var settings = new Phase2AwakeningSequence.Settings
            {
                CompletedPhase = completedPhase,
                NextPhase = phase2Controller,
                Phase1Controller = completedPhase as DeathBossController,
                Phase2Controller = phase2Controller,
                Phase2Data = _phase2Data != null ? _phase2Data : phase2Controller.Context?.Data,
                Phase1Transform = (completedPhase as Component)?.transform,
                Phase2Transform = phase2Controller.transform,
                Player = _player,
                PlayerInput = _playerInput,
                Bounds = _bounds,
                LeftArenaWall = _leftArenaWall,
                RightArenaWall = _rightArenaWall,
                LockBossDoor = LockBossDoor,
                BossHealthBarHud = _bossHealthBarHud,
                BossTitleCanvasGroup = _bossTitleCanvasGroup,
                Letterbox = _cinematicLetterbox,
                ScreenFlashOverlay = _flashOverlay,
                CameraFollow = _cameraFollow,
                HitStop = _hitStop,
                SkyRig = _skyRig,
                DefeatLightningFx = _defeatLightningFx,
                VfxSpawner = _vfxSpawner,
                SfxSource = _sfxSource,
                VoSource = _voSource,
                BossRimLight = phase2Controller.Context?.BossRimLight,
                BossCoreLight = phase2Controller.Context?.BossCoreLight,
                StartPhase2Music = StartPhase2Music,
                SwapArenaAmbience = SwapArenaAmbience,
                PlayVo = PlayVoWithDuckAndCaption,
                CollectVitalityRemnantIfNeeded = () => TryCollectVitalityRemnant(),
                ClearStrayProjectiles = ClearAllStrayProjectiles,
                CanRestorePlayerHudAndControl = CanRestoreLivePlayerHudAndControl,
                StopCutsceneAudioAndVo = StopCutsceneAudioAndReleaseVoDuck,
                WaitUnscaled = WaitUnscaled,
                UnscaledDeltaTimeProvider = UnscaledDeltaTimeProvider
            };

            return await sequence.RunAsync(settings, ct);
        }

        private void SchedulePhase2LoopAndStem(AudioClip loopClip, AudioClip overdriveClip, double startDsp)
        {
            if (loopClip != null && _musicLoopSource != null)
            {
                _musicLoopSource.Stop();
                _musicLoopSource.clip = loopClip;
                _musicLoopSource.loop = true;
                _musicLoopSource.PlayScheduled(startDsp);
            }

            if (overdriveClip != null && _musicOverdriveSource != null)
            {
                _musicOverdriveSource.Stop();
                _musicOverdriveSource.clip = overdriveClip;
                _musicOverdriveSource.loop = true;
                _musicOverdriveSource.volume = 0f;
                _musicOverdriveSource.PlayScheduled(startDsp);
            }
        }

        private void TickPhase2OverdriveStem(float unscaledDt)
        {
            if (_musicOverdriveSource == null || _isFadingMusic)
            {
                return;
            }

            if (_phase2OverdriveWaitBeat && AudioSettings.dspTime >= _phase2OverdriveFadeStartDsp)
            {
                _phase2OverdriveWaitBeat = false;
                _phase2OverdriveFading = true;
                _phase2OverdriveFadeElapsed = 0f;
            }

            if (_phase2OverdriveFading)
            {
                _phase2OverdriveFadeElapsed += unscaledDt;
                float t = Mathf.Clamp01(_phase2OverdriveFadeElapsed / Phase2OverdriveSwellSeconds);
                float smooth = t * t * (3f - 2f * t);
                _musicOverdriveSource.volume = smooth * (_musicOverdriveBaseVolume * Phase2OverdriveMaxGainRatio);
                if (t >= 1f)
                {
                    _phase2OverdriveFading = false;
                }
            }
        }

        private void TickVoDuck(float unscaledDt)
        {
            bool voActive = (_voSource != null && _voSource.isPlaying) || _voHoldRemaining > 0f;
            if (_voHoldRemaining > 0f)
            {
                _voHoldRemaining = Mathf.Max(0f, _voHoldRemaining - unscaledDt);
            }

            float targetDuck = voActive ? 1f : 0f;
            float rate = voActive ? (1f / VoDuckAttackSeconds) : (1f / VoDuckReleaseSeconds);
            float next = Mathf.MoveTowards(_voDuckNormalized, targetDuck, rate * unscaledDt);
            if (!Mathf.Approximately(next, _voDuckNormalized))
            {
                _voDuckNormalized = next;
                AudioSettingsService.SetVoDuckNormalized(_voDuckNormalized);
            }
        }

        private void BindTerminationEvents()
        {
            if (!_sessionEventsBound)
            {
                _sessionEventsBound = true;
                if (_runSession != null)
                {
                    _runSession.Defeated += OnRunDefeated;
                }

                if (_player != null && _player.Health != null)
                {
                    _player.Health.Died += OnPlayerDied;
                }
            }

            BindDefeatScreenEvent();
        }

        private void UnbindTerminationEvents()
        {
            if (_sessionEventsBound)
            {
                _sessionEventsBound = false;
                if (_runSession != null)
                {
                    _runSession.Defeated -= OnRunDefeated;
                }

                if (_player != null && _player.Health != null)
                {
                    _player.Health.Died -= OnPlayerDied;
                }
            }

            UnbindDefeatScreenEvent();
        }

        private void BindDefeatScreenEvent()
        {
            if (ReferenceEquals(_boundDefeatScreen, _defeatScreen))
            {
                return;
            }

            UnbindDefeatScreenEvent();
            if (_defeatScreen != null)
            {
                _boundDefeatScreen = _defeatScreen;
                _boundDefeatScreen.PanelShown += OnDefeatScreenPanelShown;
                if (_boundDefeatScreen.IsPanelShown)
                {
                    OnDefeatScreenPanelShown();
                }
            }
        }

        private void UnbindDefeatScreenEvent()
        {
            if (_boundDefeatScreen != null)
            {
                _boundDefeatScreen.PanelShown -= OnDefeatScreenPanelShown;
                _boundDefeatScreen = null;
            }
        }

        private void OnDefeatScreenPanelShown()
        {
            DarkFantasyHud.SetVisible(false);
            if (_bossHealthBarHud != null)
            {
                _bossHealthBarHud.SetVisible(false, immediate: true);
            }

            if (_playerInput != null && !CanRestoreLivePlayerHudAndControl())
            {
                _playerInput.enabled = false;
            }
        }

        private void OnRunDefeated() => AbortAndCleanup();

        private void OnPlayerDied(DamageInfo _) => AbortAndCleanup();

        private CancellationToken ResetSequenceCancellationToken()
        {
            CancelAndDisposeSequenceCts();
            _sequenceCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            return _sequenceCts.Token;
        }

        private void CancelAndDisposeSequenceCts()
        {
            if (_sequenceCts == null)
            {
                return;
            }

            CancellationTokenSource cts = _sequenceCts;
            _sequenceCts = null;
            try
            {
                if (!cts.IsCancellationRequested)
                {
                    cts.Cancel();
                }
            }
            catch (ObjectDisposedException)
            {
            }
            finally
            {
                cts.Dispose();
            }
        }

        private void PauseCutsceneSourcesForMenu()
        {
            if (_voSource != null && _voSource.isPlaying)
            {
                _voSource.Pause();
                _voPausedByMenu = true;
            }

            if (_sfxSource != null && _sfxSource.isPlaying)
            {
                _sfxSource.Pause();
                _sfxPausedByMenu = true;
            }
        }

        private void ResumeCutsceneSourcesFromMenu()
        {
            if (_voPausedByMenu)
            {
                _voPausedByMenu = false;
                if (_voSource != null)
                {
                    _voSource.UnPause();
                }
            }

            if (_sfxPausedByMenu)
            {
                _sfxPausedByMenu = false;
                if (_sfxSource != null)
                {
                    _sfxSource.UnPause();
                }
            }
        }

        private void TickDistantStormThunder(float unscaledDt)
        {
            if (unscaledDt <= 0f || _isAborted || IsSequenceRunning || State != BossEncounterState.Fighting)
            {
                return;
            }

            if (_subscribedPhase2 == null || !_subscribedPhase2.IsCombatActive || _subscribedPhase2.Context == null)
            {
                return;
            }

            DeathPhase2Context ctx = _subscribedPhase2.Context;
            if (ctx.IsUltActive || ctx.IsCinematicActive)
            {
                return;
            }

            BossDeathPhase2Data p2Data = _phase2Data != null ? _phase2Data : ctx.Data;
            if (p2Data == null)
            {
                return;
            }

            bool is2B = ctx.CurrentStage == DeathPhase2Stage.Stage2B;
            if (_distantStormTimer <= 0f)
            {
                _distantStormTimer = is2B
                    ? UnityEngine.Random.Range(DistantStormMin2BSeconds, DistantStormMax2BSeconds)
                    : UnityEngine.Random.Range(DistantStormMin2ASeconds, DistantStormMax2ASeconds);
                return;
            }

            _distantStormTimer -= unscaledDt;
            if (_distantStormTimer > 0f)
            {
                return;
            }

            AudioClip clipA = p2Data.Audio.LightningStrikeSfxA;
            AudioClip clipB = p2Data.Audio.LightningStrikeSfxB;
            AudioClip thunderClip = (_distantStormUseAltClip && clipB != null) ? clipB : (clipA != null ? clipA : clipB);
            _distantStormUseAltClip = !_distantStormUseAltClip;

            if (thunderClip != null)
            {
                float vol = UnityEngine.Random.Range(0.14f, 0.24f);
                float pan = UnityEngine.Random.Range(-0.55f, 0.55f);
                float pitch = UnityEngine.Random.Range(0.58f, 0.72f);
                CombatAudioHub.PlayClip(
                    thunderClip,
                    volume: vol,
                    pitchJitter: 0.04f,
                    panStereo: pan,
                    priority: AudioPriority.Low,
                    bus: AudioBus.Ambience,
                    pitchBase: pitch);
            }

            _distantStormTimer = is2B
                ? UnityEngine.Random.Range(DistantStormMin2BSeconds, DistantStormMax2BSeconds)
                : UnityEngine.Random.Range(DistantStormMin2ASeconds, DistantStormMax2ASeconds);
        }

        private void TickCorpseRimFlicker(float unscaledDt)
        {
            if (State == BossEncounterState.FakeVictoryLure &&
                !_corpseRimFlickerTriggered &&
                !IsSequenceRunning &&
                !_isAborted &&
                _player != null &&
                (_player.Health == null || _player.Health.IsAlive) &&
                _player.transform.position.x > CorpseRimFlickerTriggerX)
            {
                TriggerCorpseRimFlicker();
            }

            if (_corpseRimFlickerRemaining <= 0f)
            {
                return;
            }

            _corpseRimFlickerRemaining = Mathf.Max(0f, _corpseRimFlickerRemaining - Mathf.Max(0f, unscaledDt));
            if (_corpseFlickerLight == null)
            {
                return;
            }

            if (_corpseRimFlickerRemaining <= 0f)
            {
                _corpseFlickerLight.color = _corpseFlickerRestoreColor;
                _corpseFlickerLight.intensity = _corpseFlickerRestoreIntensity;
                return;
            }

            float u = 1f - (_corpseRimFlickerRemaining / CorpseRimFlickerDurationSeconds);
            float pulse = Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI);
            _corpseFlickerLight.color = Color.Lerp(CorpseRimPurpleColor, CorpseRimGoldColor, pulse);
            _corpseFlickerLight.intensity = Mathf.Lerp(CorpseRimBaseIntensity, CorpseRimPeakIntensity, pulse);
        }

        private void TriggerCorpseRimFlicker()
        {
            _corpseRimFlickerTriggered = true;
            _corpseRimFlickerRemaining = CorpseRimFlickerDurationSeconds;

            DeathBossController p1 = _pendingCompletedPhase as DeathBossController;
            if (p1 == null && _phases.Count > 0)
            {
                p1 = _phases[0] as DeathBossController;
            }

            _corpseFlickerLight = p1?.Context?.BossRimLight;
            if (_corpseFlickerLight != null)
            {
                _corpseFlickerRestoreColor = CorpseRimPurpleColor;
                _corpseFlickerRestoreIntensity = CorpseRimBaseIntensity;
                _corpseFlickerLight.enabled = true;
                _corpseFlickerLight.color = CorpseRimPurpleColor;
                _corpseFlickerLight.intensity = CorpseRimBaseIntensity;
            }

            Vector3 soundOrigin = p1 != null ? p1.transform.position : (_player != null ? _player.transform.position : Vector3.zero);
            float pan = CombatAudioHub.ComputeWorldPan(soundOrigin);
            AudioClip staticClip = _phase2Data != null ? _phase2Data.Audio.LightningWarnSfx : null;
            if (staticClip != null)
            {
                CombatAudioHub.PlayClip(
                    staticClip,
                    volume: 0.22f,
                    pitchJitter: 0.03f,
                    panStereo: pan,
                    priority: AudioPriority.Low,
                    bus: AudioBus.SfxGameplay,
                    pitchBase: 1.55f);
            }
            else
            {
                CombatAudioHub.TryPlay(SfxId.UiHover, 0.24f, pan, AudioPriority.Low);
            }
        }

        private void ResetCorpseRimFlickerState(bool restoreLight)
        {
            if (restoreLight && _corpseFlickerLight != null && _corpseRimFlickerRemaining > 0f)
            {
                _corpseFlickerLight.color = _corpseFlickerRestoreColor;
                _corpseFlickerLight.intensity = _corpseFlickerRestoreIntensity;
            }

            _corpseRimFlickerTriggered = false;
            _corpseRimFlickerRemaining = 0f;
            _corpseFlickerLight = null;
        }

        public void ConfigureVitalityRemnantOrb(
            Transform root,
            SpriteRenderer renderer,
            Light2D light,
            CircleCollider2D collider)
        {
            _vitalityOrbRig?.Dispose();
            _vitalityOrbRig = null;
            _vitalityRemnantRoot = root;
            _vitalityRemnantRenderer = renderer;
            _vitalityRemnantLight = light;
            _vitalityRemnantCollider = collider;
        }

        private void SpawnVitalityRemnantOrb()
        {
            float corpseX = 4.50f;
            if (_pendingCompletedPhase is Component pendingComp && pendingComp != null)
            {
                corpseX = pendingComp.transform.position.x;
            }
            else if (_phases.Count > 0 && _phases[0] is Component p0Comp && p0Comp != null)
            {
                corpseX = p0Comp.transform.position.x;
            }

            float arenaLeft = _bounds != null ? _bounds.ArenaLeftX : -12.75f;
            float floorY = _bounds != null ? _bounds.FloorY : 0f;
            float spawnX = Mathf.Clamp(corpseX + 1.35f, arenaLeft + 2.0f, 8.75f);
            float spawnY = floorY + 0.95f;

            _vitalityOrbRig ??= new VitalityRemnantOrbRig(
                _vitalityRemnantRoot,
                _vitalityRemnantRenderer,
                _vitalityRemnantLight,
                _vitalityRemnantCollider);
            _vitalityOrbRig.Spawn(new Vector2(spawnX, spawnY), ResolvePhase2Data(), transform);
        }

        private void HideVitalityRemnantOrb()
        {
            _vitalityOrbRig?.Hide();
        }

        private BossDeathPhase2Data ResolvePhase2Data()
        {
            if (_phase2Data != null)
            {
                return _phase2Data;
            }

            for (int i = 0; i < _phases.Count; i++)
            {
                if (_phases[i] is DeathPhase2Controller p2 && p2.Context?.Data != null)
                {
                    return p2.Context.Data;
                }
            }

            return null;
        }

        private static string FormatVitalityRemnantCaption(int flaskRefill, int healPercent)
        {
            if (flaskRefill > 0 && healPercent > 0)
            {
                return $"[Thu hồi Tinh Khí — +{flaskRefill} Bình Máu, +{healPercent}% HP]";
            }

            if (flaskRefill > 0)
            {
                return $"[Thu hồi Tinh Khí — +{flaskRefill} Bình Máu]";
            }

            if (healPercent > 0)
            {
                return $"[Thu hồi Tinh Khí — +{healPercent}% HP]";
            }

            return "[Thu hồi Tinh Khí]";
        }

        private void ShowPersistentDawnExitGlow()
        {
            float floorY = _bounds != null ? _bounds.FloorY : 0f;
            float rightX = _bounds != null ? _bounds.ArenaRightX : 12.75f;
            BossDeathPhase2Data p2Data = ResolvePhase2Data();
            Material lineMat = p2Data?.Vfx?.AdditiveMaterial;
            if (lineMat == null && _defeatLightningFx != null && _defeatLightningFx.PrimaryBolt != null)
            {
                lineMat = _defeatLightningFx.PrimaryBolt.sharedMaterial;
            }

            if (lineMat == null)
            {
                lineMat = p2Data?.Vfx?.FxAlphaMaterial;
            }

            _dawnExitGlowRig ??= new DawnExitGlowRig(transform, lineMat);
            _dawnExitGlowRig.Show(new Vector2(rightX + 5.8f, floorY), floorY, Phase2TrueDefeatSequence.PersistentDawnGlowAlpha);
        }

        private void HidePersistentDawnExitGlow()
        {
            _dawnExitGlowRig?.HideAll();
        }

        private void TickVitalityRemnantOrb(float unscaledDt)
        {
            if (_vitalityOrbRig == null || !_vitalityOrbRig.IsVisible)
            {
                return;
            }

            if (_isAborted || IsSequenceRunning || State != BossEncounterState.FakeVictoryLure ||
                !IsVitalityRemnantAvailable || VitalityRemnantCollected)
            {
                _vitalityOrbRig.Hide();
                return;
            }

            if (_vitalityOrbRig.Tick(unscaledDt, _player, ResolvePhase2Data()))
            {
                TryCollectVitalityRemnant();
            }
        }

        private sealed class VitalityRemnantOrbRig
        {
            private Transform _root;
            private SpriteRenderer _renderer;
            private Light2D _light;
            private CircleCollider2D _collider;
            private bool _ownsRuntimeRoot;
            private Vector2 _basePosition;
            private Vector2 _currentPosition;
            private float _elapsed;

            public bool IsVisible { get; private set; }
            public Vector2 Position => _currentPosition;

            public VitalityRemnantOrbRig(
                Transform root,
                SpriteRenderer renderer,
                Light2D light,
                CircleCollider2D collider)
            {
                _root = root;
                _renderer = renderer;
                _light = light;
                _collider = collider;
            }

            public void Spawn(Vector2 worldPos, BossDeathPhase2Data phase2Data, Transform fallbackParent)
            {
                EnsureVisuals(phase2Data, fallbackParent);
                _basePosition = worldPos;
                _currentPosition = worldPos;
                _elapsed = 0f;
                IsVisible = true;

                if (_root != null)
                {
                    _root.gameObject.SetActive(true);
                    _root.position = new Vector3(worldPos.x, worldPos.y, 0f);
                }

                Sprite[] frames = phase2Data != null ? phase2Data.Vfx.VitalityRemnantFrames : Array.Empty<Sprite>();
                if (_renderer != null)
                {
                    if (frames.Length > 0 && frames[0] != null)
                    {
                        _renderer.sprite = frames[0];
                    }

                    _renderer.enabled = true;
                }

                if (_light != null)
                {
                    _light.color = VitalityOrbLightColor;
                    _light.intensity = 0.95f;
                    _light.pointLightOuterRadius = 2.4f;
                    _light.enabled = true;
                }

                if (_collider != null)
                {
                    _collider.isTrigger = true;
                    _collider.radius = VitalityOrbCollectRadius;
                    _collider.enabled = true;
                }
            }

            public void Hide()
            {
                IsVisible = false;
                if (_renderer != null) _renderer.enabled = false;
                if (_light != null) _light.enabled = false;
                if (_collider != null) _collider.enabled = false;
                if (_root != null) _root.gameObject.SetActive(false);
            }

            public bool Tick(float dt, PlayerController player, BossDeathPhase2Data phase2Data)
            {
                if (!IsVisible || dt <= 0f)
                {
                    return false;
                }

                _elapsed += dt;

                Sprite[] frames = phase2Data != null ? phase2Data.Vfx.VitalityRemnantFrames : Array.Empty<Sprite>();
                if (_renderer != null && frames.Length > 0)
                {
                    int frameIndex = Mathf.FloorToInt(_elapsed * VitalityOrbFrameRate) % frames.Length;
                    Sprite sprite = frames[frameIndex];
                    if (sprite != null)
                    {
                        _renderer.sprite = sprite;
                    }
                }

                if (player != null && (player.Health == null || player.Health.IsAlive))
                {
                    Vector2 heroCenter = (Vector2)player.transform.position + new Vector2(0f, 0.85f);
                    float dist = Vector2.Distance(_currentPosition, heroCenter);
                    if (dist <= VitalityOrbCollectRadius)
                    {
                        return true;
                    }

                    if (dist <= VitalityOrbMagnetRadius)
                    {
                        float pullSpeed = Mathf.Lerp(9.5f, 4.5f, dist / VitalityOrbMagnetRadius);
                        _basePosition = Vector2.MoveTowards(_basePosition, heroCenter, pullSpeed * dt);
                        if (Vector2.Distance(_basePosition, heroCenter) <= VitalityOrbCollectRadius)
                        {
                            _currentPosition = _basePosition;
                            SyncRootPosition();
                            return true;
                        }
                    }
                }

                float bobOffset = Mathf.Sin(_elapsed * (Mathf.PI * 2f * VitalityOrbBobHz)) * VitalityOrbBobAmplitude;
                _currentPosition = new Vector2(_basePosition.x, _basePosition.y + bobOffset);
                SyncRootPosition();

                if (_light != null)
                {
                    _light.intensity = 0.90f + 0.18f * Mathf.Sin(_elapsed * 4.5f);
                }

                return false;
            }

            public void Dispose()
            {
                Hide();
                if (_ownsRuntimeRoot && _root != null)
                {
                    if (Application.isPlaying)
                    {
                        UnityEngine.Object.Destroy(_root.gameObject);
                    }
                    else
                    {
                        UnityEngine.Object.DestroyImmediate(_root.gameObject);
                    }

                    _root = null;
                    _renderer = null;
                    _light = null;
                    _collider = null;
                    _ownsRuntimeRoot = false;
                }
            }

            private void EnsureVisuals(BossDeathPhase2Data phase2Data, Transform fallbackParent)
            {
                if (_root == null)
                {
                    var go = new GameObject("__VitalityRemnantOrb");
                    if (fallbackParent != null)
                    {
                        go.transform.SetParent(fallbackParent, true);
                    }

                    _root = go.transform;
                    _ownsRuntimeRoot = true;
                }

                if (_renderer == null && !_root.TryGetComponent(out _renderer))
                {
                    _renderer = _root.gameObject.AddComponent<SpriteRenderer>();
                    _renderer.sortingLayerName = "VFX";
                    _renderer.sortingOrder = 22;
                    Material mat = phase2Data != null
                        ? (phase2Data.Vfx.FxAlphaMaterial != null ? phase2Data.Vfx.FxAlphaMaterial : phase2Data.Vfx.AdditiveMaterial)
                        : null;
                    if (mat != null)
                    {
                        _renderer.sharedMaterial = mat;
                    }
                }

                if (_light == null && !_root.TryGetComponent(out _light))
                {
                    _light = _root.gameObject.AddComponent<Light2D>();
                    _light.lightType = Light2D.LightType.Point;
                    _light.color = VitalityOrbLightColor;
                    _light.intensity = 0.95f;
                    _light.pointLightInnerRadius = 0.45f;
                    _light.pointLightOuterRadius = 2.4f;
                }

                if (_collider == null && !_root.TryGetComponent(out _collider))
                {
                    _collider = _root.gameObject.AddComponent<CircleCollider2D>();
                    _collider.isTrigger = true;
                    _collider.radius = VitalityOrbCollectRadius;
                }
            }

            private void SyncRootPosition()
            {
                if (_root != null)
                {
                    _root.position = new Vector3(_currentPosition.x, _currentPosition.y, 0f);
                }
            }
        }

        private sealed class DawnExitGlowRig
        {
            private const int ShaftCount = 3;
            private static readonly float[] RayXOffsets = { -4.4f, -1.8f, 0.5f };
            private static readonly float[] RayTopWidths = { 1.8f, 2.5f, 1.6f };
            private static readonly float[] RayBotWidths = { 3.2f, 4.4f, 2.8f };
            private static readonly float[] RayAlphas = { 0.24f, 0.34f, 0.24f };
            private static readonly Color DawnMoonRayColor = new Color32(214, 238, 255, 255);
            private static readonly Color DawnGoldRayColor = new Color32(255, 232, 176, 255);

            private GameObject _root;
            private readonly LineRenderer[] _shafts = new LineRenderer[ShaftCount];
            private Light2D _exitLight;

            public bool IsVisible { get; private set; }

            public DawnExitGlowRig(Transform parent, Material lineMat)
            {
                _root = new GameObject("__Phase2DawnExitGlow");
                if (parent != null)
                {
                    _root.transform.SetParent(parent, false);
                }

                for (int i = 0; i < ShaftCount; i++)
                {
                    var shaftGo = new GameObject($"DawnPersistentRayShaft_{i}");
                    shaftGo.transform.SetParent(_root.transform, false);
                    LineRenderer lr = shaftGo.AddComponent<LineRenderer>();
                    lr.useWorldSpace = true;
                    lr.loop = false;
                    lr.numCapVertices = 0;
                    lr.numCornerVertices = 0;
                    lr.sortingLayerName = "VFX";
                    lr.sortingOrder = 12 + i;
                    if (lineMat != null)
                    {
                        lr.sharedMaterial = lineMat;
                    }

                    lr.enabled = false;
                    _shafts[i] = lr;
                }

                var lightGo = new GameObject("DawnPersistentExitLight");
                lightGo.transform.SetParent(_root.transform, false);
                _exitLight = lightGo.AddComponent<Light2D>();
                _exitLight.lightType = Light2D.LightType.Point;
                _exitLight.color = Color.Lerp(DawnMoonRayColor, DawnGoldRayColor, 0.65f);
                _exitLight.intensity = 0f;
                _exitLight.pointLightInnerRadius = 2.2f;
                _exitLight.pointLightOuterRadius = 8.5f;
                _exitLight.enabled = false;
            }

            public void Show(Vector2 exitBasePos, float floorY, float alphaScale)
            {
                if (_root == null)
                {
                    return;
                }

                float baseAlpha = Mathf.Clamp01(alphaScale);
                bool show = baseAlpha > 0.01f;
                IsVisible = show;

                for (int i = 0; i < ShaftCount; i++)
                {
                    LineRenderer lr = _shafts[i];
                    if (lr == null) continue;
                    lr.enabled = show;
                    if (!show) continue;

                    float scaleW = 1.15f;
                    float baseX = exitBasePos.x + RayXOffsets[i];
                    lr.positionCount = 2;
                    lr.SetPosition(0, new Vector3(baseX - 4.4f, floorY + 14.5f, 0f));
                    lr.SetPosition(1, new Vector3(baseX, floorY + 0.1f, 0f));
                    lr.startWidth = RayTopWidths[i] * scaleW;
                    lr.endWidth = RayBotWidths[i] * scaleW;
                    Color rayColor = i == 2 ? DawnGoldRayColor : Color.Lerp(DawnMoonRayColor, DawnGoldRayColor, 0.35f + i * 0.25f);
                    lr.startColor = new Color(rayColor.r, rayColor.g, rayColor.b, 0.04f * baseAlpha);
                    lr.endColor = new Color(rayColor.r, rayColor.g, rayColor.b, RayAlphas[i] * baseAlpha);
                }

                if (_exitLight != null)
                {
                    _exitLight.enabled = show;
                    if (show)
                    {
                        _exitLight.transform.position = new Vector3(exitBasePos.x - 1.2f, floorY + 2.4f, 0f);
                        _exitLight.color = Color.Lerp(DawnMoonRayColor, DawnGoldRayColor, 0.65f);
                        _exitLight.intensity = 1.85f * baseAlpha;
                    }
                }
            }

            public void HideAll()
            {
                IsVisible = false;
                for (int i = 0; i < _shafts.Length; i++)
                {
                    if (_shafts[i] != null)
                    {
                        _shafts[i].enabled = false;
                    }
                }

                if (_exitLight != null)
                {
                    _exitLight.intensity = 0f;
                    _exitLight.enabled = false;
                }
            }

            public void Dispose()
            {
                HideAll();
                if (_root != null)
                {
                    if (Application.isPlaying)
                    {
                        UnityEngine.Object.Destroy(_root);
                    }
                    else
                    {
                        UnityEngine.Object.DestroyImmediate(_root);
                    }

                    _root = null;
                    _exitLight = null;
                }
            }
        }
    }
}
