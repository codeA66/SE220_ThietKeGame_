using System;
using System.Threading;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Player;
using DeadCells.RunFlow;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Single owner for ExitToAdeleSequence at Main_Level's Exit Door.
    /// Hooks LevelExitTrigger via SetCustomTransitionHandler in OnEnable and unregisters cleanly
    /// in OnDisable/OnDestroy only when still holding its own bound delegate.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ExitToDeathTrigger : MonoBehaviour
    {
        [Header("Scene References")]
        [SerializeField] private LevelExitTrigger _exitTrigger;
        [SerializeField] private RunSession _runSession;
        [SerializeField] private PlayerController _player;
        [SerializeField] private CameraFollow2D _cameraFollow;
        [SerializeField] private BossScreenFadeOverlay _fadeOverlay;
        [SerializeField] private HitStop _hitStop;
        [SerializeField] private VfxSpawner _vfxSpawner;

        [Header("Cinematic Assets")]
        [SerializeField] private DeathChainEntity _chainPrefab;
        [SerializeField] private SpriteRenderer _whiteGradientOverlay;
        [SerializeField] private VfxDefinition _chainGrabVfx;
        [SerializeField] private AudioClip _chainGrabSfx;
        [SerializeField] private AudioSource _sfxSource;

        [Header("Transition Settings")]
        [SerializeField] private int _deathArenaBuildIndex = 2;
        [SerializeField, Min(1f)] private float _diveSpeed = ExitToAdeleSequence.DefaultDiveSpeed;

        private Func<RunSession, bool> _boundHandler;
        private CancellationTokenSource _sequenceCts;
        private Awaitable _activeSequenceTask;
        private bool _hasTriggered;
        private bool _deathEventsBound;

        public Func<float, CancellationToken, Awaitable> WaitUnscaled { get; set; }
        public Func<float> UnscaledDeltaTimeProvider { get; set; }
        public Func<int, bool> SceneLoader { get; set; }

        public bool HasTriggered => _hasTriggered;
        public bool LastSceneLoadStarted { get; private set; }
        public int TriggerInvocationCount { get; private set; }
        public LevelExitTrigger ExitTrigger => _exitTrigger;
        internal Awaitable ActiveSequenceTask => _activeSequenceTask;

        private void Awake()
        {
            EnsureReferences();
            _boundHandler = HandleExitTransition;
        }

        private void OnEnable()
        {
            EnsureReferences();
            _boundHandler ??= HandleExitTransition;

            if (_exitTrigger != null)
            {
                _exitTrigger.SetCustomTransitionHandler(_boundHandler);
            }

            BindDeathCancellationEvents();
        }

        private void OnDisable()
        {
            UnbindDeathCancellationEvents();
            CancelAndDisposeSequenceCts();
            UnregisterTransitionHandlerIfOwned();
        }

        private void OnDestroy()
        {
            UnbindDeathCancellationEvents();
            CancelAndDisposeSequenceCts();
            UnregisterTransitionHandlerIfOwned();
        }

        public void Configure(
            LevelExitTrigger exitTrigger,
            RunSession runSession,
            PlayerController player,
            CameraFollow2D cameraFollow = null,
            BossScreenFadeOverlay fadeOverlay = null,
            HitStop hitStop = null,
            VfxSpawner vfxSpawner = null,
            DeathChainEntity chainPrefab = null,
            SpriteRenderer whiteGradientOverlay = null,
            VfxDefinition chainGrabVfx = null,
            AudioClip chainGrabSfx = null,
            AudioSource sfxSource = null,
            int deathArenaBuildIndex = 2,
            float diveSpeed = ExitToAdeleSequence.DefaultDiveSpeed)
        {
            UnbindDeathCancellationEvents();
            UnregisterTransitionHandlerIfOwned();

            _exitTrigger = exitTrigger;
            _runSession = runSession;
            _player = player;
            _cameraFollow = cameraFollow;
            _fadeOverlay = fadeOverlay;
            _hitStop = hitStop;
            _vfxSpawner = vfxSpawner;
            _chainPrefab = chainPrefab;
            _whiteGradientOverlay = whiteGradientOverlay;
            _chainGrabVfx = chainGrabVfx;
            _chainGrabSfx = chainGrabSfx;
            _sfxSource = sfxSource;
            _deathArenaBuildIndex = deathArenaBuildIndex;
            _diveSpeed = Mathf.Max(1f, diveSpeed);

            _boundHandler ??= HandleExitTransition;
            if (isActiveAndEnabled)
            {
                if (_exitTrigger != null)
                {
                    _exitTrigger.SetCustomTransitionHandler(_boundHandler);
                }

                BindDeathCancellationEvents();
            }
        }

        public void ResetForTests()
        {
            CancelAndDisposeSequenceCts();
            _hasTriggered = false;
            LastSceneLoadStarted = false;
            TriggerInvocationCount = 0;
            _activeSequenceTask = default;
        }

        public void AbortSequence()
        {
            CancelAndDisposeSequenceCts();
        }

        public bool HandleExitTransition(RunSession session)
        {
            RunSession activeSession = session != null ? session : _runSession;
            if (activeSession == null || activeSession.IsEnded)
            {
                return false;
            }

            if (_hasTriggered)
            {
                // Keep consuming duplicate trigger overlaps so LevelExitTrigger never falls through to CompleteRun.
                return true;
            }

            _hasTriggered = true;
            TriggerInvocationCount++;
            LastSceneLoadStarted = false;

            CancelAndDisposeSequenceCts();
            _sequenceCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            _activeSequenceTask = RunExitSequenceAsync(activeSession, _sequenceCts);
            return true;
        }

        private async Awaitable RunExitSequenceAsync(RunSession session, CancellationTokenSource ownedCts)
        {
            try
            {
                var sequence = new ExitToAdeleSequence();
                var settings = new ExitToAdeleSequence.Settings
                {
                    RunSession = session,
                    Player = _player,
                    CameraFollow = _cameraFollow,
                    FadeOverlay = _fadeOverlay,
                    HitStop = _hitStop,
                    VfxSpawner = _vfxSpawner,
                    ChainPrefab = _chainPrefab,
                    WhiteGradientOverlay = _whiteGradientOverlay,
                    ChainGrabVfx = _chainGrabVfx,
                    ChainGrabSfx = _chainGrabSfx,
                    SfxSource = _sfxSource,
                    DeathArenaBuildIndex = _deathArenaBuildIndex,
                    DiveSpeed = _diveSpeed,
                    WaitUnscaled = WaitUnscaled,
                    UnscaledDeltaTimeProvider = UnscaledDeltaTimeProvider,
                    SceneLoader = SceneLoader
                };

                LastSceneLoadStarted = await sequence.RunAsync(settings, ownedCts.Token);
            }
            finally
            {
                if (ReferenceEquals(_sequenceCts, ownedCts))
                {
                    _sequenceCts = null;
                }

                ownedCts.Dispose();
            }
        }

        private void EnsureReferences()
        {
            if (_exitTrigger == null)
            {
                TryGetComponent(out _exitTrigger);
            }

            if (_runSession == null && _exitTrigger != null)
            {
                _runSession = _exitTrigger.Session;
            }
        }

        private void BindDeathCancellationEvents()
        {
            if (_deathEventsBound)
            {
                return;
            }

            _deathEventsBound = true;
            if (_runSession != null)
            {
                _runSession.Defeated += OnPlayerDefeated;
            }

            if (_player != null && _player.Health != null)
            {
                _player.Health.Died += OnPlayerDied;
            }
        }

        private void UnbindDeathCancellationEvents()
        {
            if (!_deathEventsBound)
            {
                return;
            }

            _deathEventsBound = false;
            if (_runSession != null)
            {
                _runSession.Defeated -= OnPlayerDefeated;
            }

            if (_player != null && _player.Health != null)
            {
                _player.Health.Died -= OnPlayerDied;
            }
        }

        private void OnPlayerDefeated() => CancelAndDisposeSequenceCts();

        private void OnPlayerDied(DamageInfo _) => CancelAndDisposeSequenceCts();

        private void UnregisterTransitionHandlerIfOwned()
        {
            if (_exitTrigger != null && _boundHandler != null && ReferenceEquals(_exitTrigger.CustomTransitionHandler, _boundHandler))
            {
                _exitTrigger.SetCustomTransitionHandler(null);
            }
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
