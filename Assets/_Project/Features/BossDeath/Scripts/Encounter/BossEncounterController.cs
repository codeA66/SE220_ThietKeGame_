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

        public const float DefaultAmbushFallbackMinX = 10.50f;
        public const float AmbushHeroClampMaxX = 11.60f;
        private const int DefaultBetweenPhaseFlaskRefill = 2;
        private const float DefaultBetweenPhaseHealRatio = 0.30f;
        private const float DefaultMusicVolume = 0.75f;
        private const float DefaultArenaAmbienceVolume = 0.45f;
        private const float DefeatMusicFadeOutSeconds = 0.80f;
        private const float StopMusicFadeOutSeconds = 0.60f;
        private const double MusicDspScheduleLeadSeconds = 0.08;
        private const double StreamingSkipIntroDspScheduleLeadSeconds = 0.25;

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

        private const float Phase2BeatSeconds = 0.40f;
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
            if (hitStop != null)
            {
                if (!hitStop.IsMenuPaused)
                {
                    if (hitStop.enabled)
                    {
                        hitStop.enabled = false;
                        hitStop.enabled = true;
                    }

                    Time.timeScale = 1f;
                }
            }
            else
            {
                Time.timeScale = 1f;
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
            TickAudioFades(Time.unscaledDeltaTime);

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
            if (_encounterStarted || _isAborted || _phases.Count == 0)
            {
                return;
            }

            _encounterStarted = true;
            _currentPhaseIndex = 0;
            LastIntroWasSkipped = false;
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

            int flaskRefill = _phase2Data != null
                ? _phase2Data.BetweenPhaseFlaskRefill
                : DefaultBetweenPhaseFlaskRefill;
            _player.Flasks?.RefillCharges(flaskRefill);

            if (_player.Health != null && _player.Health.IsAlive)
            {
                float healRatio = _phase2Data != null
                    ? _phase2Data.BetweenPhaseHealRatio
                    : DefaultBetweenPhaseHealRatio;
                int healAmount = Mathf.RoundToInt(_player.Health.Max * Mathf.Max(0f, healRatio));
                if (healAmount > 0)
                {
                    _player.Health.Heal(healAmount);
                }
            }

            _player.Context?.Bow?.ResetShots();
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
            StopVoiceOverAudio();
            _voHoldRemaining = 0f;
            _voDuckNormalized = 0f;
            _phase2OverdriveWaitBeat = false;
            _phase2OverdriveFading = false;
            AudioSettingsService.SetVoDuckNormalized(0f);
            if (_skyRig != null)
            {
                _skyRig.ResetEclipseImmediate();
            }

            if (_bossHealthBarHud != null)
            {
                _bossHealthBarHud.SetVisible(false, immediate: true);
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

            bool playerAlive = _player == null || _player.Health == null || _player.Health.IsAlive;
            bool defeatPanelShown = _boundDefeatScreen != null && _boundDefeatScreen.IsPanelShown;
            if (playerAlive && !defeatPanelShown)
            {
                DarkFantasyHud.SetVisible(true);
            }

            MinimapHud.SetSequenceBlocked(false);
            if (_player != null && playerAlive)
            {
                _player.RestorePlayerControlAndPhysics();
            }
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
                    ClearStrayProjectiles = ClearStrayProjectilesCallback,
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

                DarkFantasyHud.SetVisible(true);
                MinimapHud.SetSequenceBlocked(false);
                if (_player != null) _player.RestorePlayerControlAndPhysics();

                if (_player != null && (_player.Health == null || _player.Health.IsAlive))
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

                    DarkFantasyHud.SetVisible(true);
                    MinimapHud.SetSequenceBlocked(false);
                    if (_player != null) _player.RestorePlayerControlAndPhysics();
                }
            }
        }

        private void TriggerFakeVictoryAmbush()
        {
            if (_isAborted || _defeatStarted || _phaseTransitionInProgress || State != BossEncounterState.FakeVictoryLure)
            {
                return;
            }

            int nextPhaseIndex = _currentPhaseIndex + 1;
            if (nextPhaseIndex >= _phases.Count)
            {
                return;
            }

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
            DisarmPhase2AmbushTrigger();
            IsFakeVictoryDoorUnlocked = false;
            IsExitUnlocked = false;
            SetExitTriggerEnabled(false);

            _leftArenaWall?.Close(animate: true, playSfx: true);
            _rightArenaWall?.Close(animate: true, playSfx: true);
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
                        phase2Final.TrueDefeatState.PlayVo = PlayVoWithDuckAndCaption;
                        phase2Final.TrueDefeatState.UnlockTrueVictoryExit = UnlockTrueVictoryExit;
                    }

                    await finalPhase.RunDefeatSequenceAsync(ct);
                }

                ct.ThrowIfCancellationRequested();

                StopBossMusic(restoreAmbientImmediately: false);
                RestorePostFightAmbience(immediate: false);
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

                DarkFantasyHud.SetVisible(true);
                MinimapHud.SetSequenceBlocked(false);
                if (_player != null) _player.RestorePlayerControlAndPhysics();

                if (!canceled && !ct.IsCancellationRequested &&
                    _player != null &&
                    (_player.Health == null || _player.Health.IsAlive))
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

            DarkFantasyHud.SetVisible(true);

            if (_player != null && _player.IsInForcedLock)
            {
                _player.RestorePlayerControlAndPhysics();
            }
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

        private void StopVoiceOverAudio()
        {
            if (_voSource != null && _voSource.isPlaying)
            {
                _voSource.Stop();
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

            CombatAudioHub.FadeAmbient(0f, 0.25f);
            FadeArenaAmbience(0.25f, 0.45f);

            if (!Application.isPlaying)
            {
                _phase2LoopStartDsp = 0.0;
                return;
            }

            if (_musicIntroSource != null) _musicIntroSource.volume = _musicIntroBaseVolume;
            if (_musicLoopSource != null) _musicLoopSource.volume = _musicLoopBaseVolume;
            if (_musicOverdriveSource != null) _musicOverdriveSource.volume = 0f;

            if (loopClip != null && loopClip.loadState == AudioDataLoadState.Unloaded)
            {
                loopClip.LoadAudioData();
            }

            if (overdriveClip != null && overdriveClip.loadState == AudioDataLoadState.Unloaded)
            {
                overdriveClip.LoadAudioData();
            }

            double nowDsp = AudioSettings.dspTime;
            if (!skipIntro && introClip != null && _musicIntroSource != null && introClip.samples > 0 && introClip.frequency > 0)
            {
                double tIntroStart = nowDsp + MusicDspScheduleLeadSeconds;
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

                bool anyStreaming =
                    (loopClip != null && loopClip.loadType == AudioClipLoadType.Streaming) ||
                    (overdriveClip != null && overdriveClip.loadType == AudioClipLoadType.Streaming);
                double scheduleLead = anyStreaming ? StreamingSkipIntroDspScheduleLeadSeconds : MusicDspScheduleLeadSeconds;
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

            double nowDsp = AudioSettings.dspTime;
            if (nowDsp < _phase2LoopStartDsp)
            {
                _phase2OverdriveFadeStartDsp = _phase2LoopStartDsp;
            }
            else
            {
                double elapsedLoop = nowDsp - _phase2LoopStartDsp;
                double mod = elapsedLoop % Phase2BeatSeconds;
                double nextBeatOffset = mod > 1e-4 ? Phase2BeatSeconds - mod : 0.0;
                _phase2OverdriveFadeStartDsp = nowDsp + nextBeatOffset;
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

        private void RestorePostFightAmbience(bool immediate)
        {
            if (_arenaAmbienceSource != null)
            {
                // Keep CombatAudioHub procedural drone muted while restoring authored death_arena_amb.ogg.
                CombatAudioHub.SetAmbientMultiplier(0f);
                if (_baseArenaAmbienceClip != null && _arenaAmbienceSource.clip != _baseArenaAmbienceClip)
                {
                    SwapArenaAmbience(_baseArenaAmbienceClip, 1f, immediate ? 0f : 0.85f);
                }
                else
                {
                    FadeArenaAmbience(1f, immediate ? 0f : 0.85f);
                }

                return;
            }

            if (immediate)
            {
                CombatAudioHub.SetAmbientMultiplier(1f);
            }
            else
            {
                CombatAudioHub.FadeAmbient(1f, 0.5f);
            }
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

            _subscribedPhase2 = null;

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
                SfxSource = _sfxSource,
                VoSource = _voSource,
                BossRimLight = phase2Controller.Context?.BossRimLight,
                BossCoreLight = phase2Controller.Context?.BossCoreLight,
                StartPhase2Music = StartPhase2Music,
                SwapArenaAmbience = SwapArenaAmbience,
                PlayVo = PlayVoWithDuckAndCaption,
                CollectVitalityRemnantIfNeeded = () => TryCollectVitalityRemnant(),
                ClearStrayProjectiles = ClearStrayProjectilesCallback,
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
    }
}
