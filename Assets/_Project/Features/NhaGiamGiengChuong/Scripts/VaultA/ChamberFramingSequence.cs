using System.Collections;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.HUD;
using DeadCells.Player;
using UnityEngine;

namespace DeadCells.NhaGiamGiengChuong
{
    /// <summary>
    /// One-shot skippable (0.6s Hold-to-Skip) framing sequence inside Room_VaultA following the
    /// Cutscene Sandbox Contract: unscaled waits, try/finally restoration, MinimapHud sequence block,
    /// atomic end-state snap on skip, and 0.5s post-cutscene invulnerability grace after control restore.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ChamberFramingSequence : MonoBehaviour
    {
        public const float SkipHoldSeconds = 0.6f;
        public const float PostCutsceneGraceSeconds = 0.5f;
        [SerializeField] private LevelRunController _run;
        [SerializeField] private PlayerController _player;
        [SerializeField] private Health _playerHealth;
        [SerializeField] private BoxCollider2D _playerCollider;
        [SerializeField] private BoxCollider2D _triggerZone;
        [SerializeField] private CameraFollow2D _cameraFollow;
        [SerializeField] private ScreenFadeOverlay _fader;
        [SerializeField] private AudioSource _chamberAudio;
        [SerializeField] private AudioSource _introAudio;
        [SerializeField] private float _targetAudioVolume = 0.34f;
        [SerializeField] private Canvas _gameplayHud;
        [SerializeField] private GameObject _statsStrip;
        [SerializeField] private WallInscription _inscription;
        [SerializeField] private float _walkTargetX = 190.0f;
        [SerializeField] private float _walkSpeedMultiplier = 0.38f;
        [SerializeField] private Vector2 _cameraFocusPoint = new Vector2(191.5f, 37.2f);
        [SerializeField] private float _focusSmoothTime = 1.5f;
        [SerializeField] private float _focusOrthoSize = 5.2f;
        [SerializeField] private float _holdDuration = 3.2f;
        [SerializeField] private float _returnSmoothTime = 0.9f;
        [SerializeField] private float _letterboxDuration = 0.4f;
        [SerializeField] private float _audioFadeInDuration = 1.0f;

        private bool _hasPlayed;
        private bool _isPlaying;
        private bool _hudWasVisible;
        private bool _stripWasVisible;
        private bool _minimapLockedBySequence;
        private bool _runSubscribed;
        private Coroutine _activeCoroutine;
        private Coroutine _audioFadeCoroutine;
        private Coroutine _letterboxCoroutine;

        public bool HasPlayed => _hasPlayed;
        public bool IsPlaying => _isPlaying;
        public BoxCollider2D TriggerZone => _triggerZone;
        public AudioSource ChamberAudio => _chamberAudio;
        public AudioSource IntroAudio => _introAudio;
        public Vector2 CameraFocusPoint => _cameraFocusPoint;
        public float FocusOrthoSize => _focusOrthoSize;
        public WallInscription Inscription => _inscription;

        public void Configure(
            LevelRunController run,
            PlayerController player,
            Health playerHealth,
            BoxCollider2D playerCollider,
            BoxCollider2D triggerZone,
            CameraFollow2D cameraFollow,
            ScreenFadeOverlay fader,
            AudioSource chamberAudio,
            float targetAudioVolume,
            Canvas gameplayHud,
            GameObject statsStrip,
            WallInscription inscription,
            float walkTargetX = 190.0f,
            float walkSpeedMultiplier = 0.38f,
            Vector2? cameraFocusPoint = null,
            float focusSmoothTime = 1.5f,
            float focusOrthoSize = 5.2f,
            float holdDuration = 3.2f,
            float returnSmoothTime = 0.9f,
            AudioSource introAudio = null)
        {
            _run = run;
            _player = player;
            _playerHealth = playerHealth;
            _playerCollider = playerCollider;
            _triggerZone = triggerZone;
            _cameraFollow = cameraFollow;
            _fader = fader;
            _chamberAudio = chamberAudio;
            _introAudio = introAudio;
            _targetAudioVolume = Mathf.Clamp01(targetAudioVolume);
            _gameplayHud = gameplayHud;
            _statsStrip = statsStrip;
            _inscription = inscription;
            _walkTargetX = walkTargetX;
            _walkSpeedMultiplier = walkSpeedMultiplier;
            _cameraFocusPoint = cameraFocusPoint ?? new Vector2(191.5f, 37.2f);
            _focusSmoothTime = focusSmoothTime;
            _focusOrthoSize = focusOrthoSize;
            _holdDuration = holdDuration;
            _returnSmoothTime = returnSmoothTime;
            _hasPlayed = false;
            _isPlaying = false;
            UnsubscribeRun();
            SubscribeRun();
        }

        private void Awake() => SubscribeRun();

        private void OnEnable() => SubscribeRun();

        private void Update()
        {
            if (_hasPlayed || _isPlaying)
                return;
            if (!CanTriggerNow())
                return;
            TryTrigger();
        }

        private void OnDisable()
        {
            UnsubscribeRun();
            StopAudioFade();
            StopLetterboxSlide();
            if (_activeCoroutine != null)
            {
                StopCoroutine(_activeCoroutine);
                _activeCoroutine = null;
            }
            if (_isPlaying)
                RestoreStateAfterInterrupt(restoreHud: _run == null || _run.IsPlaying);
            else
                ReleaseMinimapLock();
        }

        private void OnDestroy()
        {
            UnsubscribeRun();
            StopLetterboxSlide();
            ReleaseMinimapLock();
        }

        public void FadeChamberAudio(float targetVolume, float duration, bool stopAtZero)
        {
            if (_chamberAudio == null && _introAudio == null)
                return;
            StopAudioFade();
            float clamped = Mathf.Clamp01(targetVolume);
            if (clamped > 0.001f && _chamberAudio != null && _chamberAudio.clip != null && !_chamberAudio.isPlaying)
            {
                _chamberAudio.loop = true;
                _chamberAudio.volume = 0f;
                _chamberAudio.Play();
            }

            if (duration <= 0f || !isActiveAndEnabled || !Application.isPlaying)
            {
                ApplyMusicVolume(clamped, stopAtZero && clamped <= 0.001f);
                return;
            }
            _audioFadeCoroutine = StartCoroutine(FadeAudioRoutine(clamped, duration, stopAtZero));
        }

        private void SubscribeRun()
        {
            if (_runSubscribed || _run == null)
                return;
            _run.Finished += OnRunFinished;
            _runSubscribed = true;
        }

        private void UnsubscribeRun()
        {
            if (!_runSubscribed || _run == null)
                return;
            _run.Finished -= OnRunFinished;
            _runSubscribed = false;
        }

        private void OnRunFinished(LevelOutcome _)
        {
            StopAudioFade();
            StopLetterboxSlide();
            if (_introAudio != null && _introAudio.isPlaying)
                _introAudio.Stop();
            if (_chamberAudio != null && _chamberAudio.isPlaying)
                _chamberAudio.Stop();
            if (_activeCoroutine != null)
            {
                StopCoroutine(_activeCoroutine);
                _activeCoroutine = null;
            }
            if (_isPlaying)
                RestoreStateAfterInterrupt(restoreHud: false);
            else
                ReleaseMinimapLock();
        }

        public bool TryTrigger()
        {
            if (!CanTriggerNow())
                return false;
            _activeCoroutine = StartCoroutine(ExecuteSequenceRoutine());
            return true;
        }

        public IEnumerator ExecuteSequenceRoutine()
        {
            _hasPlayed = true;
            _isPlaying = true;
            bool skipped = false;
            float skipHoldElapsed = 0f;

            try
            {
                CaptureAndHideHud();

                if (_player != null)
                    _player.EnterTransitionLock();

                StartChamberAudioFadeIn();

                // Wait for feet to touch solid floor if player entered mid-jump/roll (unscaled & pause-safe).
                float groundWait = 0f;
                while (_player != null && _player.Context != null && !_player.Context.IsGrounded && groundWait < 2.0f)
                {
                    float udt = Time.unscaledDeltaTime;
                    if (Time.timeScale > 0f)
                    {
                        groundWait += udt;
                        if (AdvanceSkipHold(ref skipHoldElapsed, udt))
                        {
                            skipped = true;
                            break;
                        }
                    }
                    yield return null;
                }

                if (!skipped)
                {
                    if (_player != null)
                        _player.BeginScriptedWalk(_walkTargetX, _walkSpeedMultiplier);

                    if (_cameraFollow != null)
                        _cameraFollow.BeginFocusOverride(_cameraFocusPoint, _focusSmoothTime, _focusOrthoSize, bypassBounds: false);

                    if (_fader != null)
                    {
                        float lbDur = _holdDuration > 0f ? _letterboxDuration : 0f;
                        StopLetterboxSlide();
                        if (lbDur > 0f)
                            _letterboxCoroutine = StartCoroutine(_fader.SlideLetterbox(1f, lbDur));
                        else
                            _fader.SetLetterbox(1f);
                    }

                    // Wait until player reaches viewing point (bounded by safety timeout).
                    float walkElapsed = 0f;
                    while (_player != null && !_player.HasArrivedAtScriptedTarget && walkElapsed < 4.5f)
                    {
                        float udt = Time.unscaledDeltaTime;
                        if (Time.timeScale > 0f)
                        {
                            walkElapsed += udt;
                            if (AdvanceSkipHold(ref skipHoldElapsed, udt))
                            {
                                skipped = true;
                                break;
                            }
                        }
                        yield return null;
                    }
                }

                // Quiet hold on illuminated tapestry + sanctuary reveal music (zero text).
                if (!skipped && _holdDuration > 0f)
                {
                    float held = 0f;
                    while (held < _holdDuration)
                    {
                        float udt = Time.unscaledDeltaTime;
                        if (Time.timeScale > 0f)
                        {
                            held += udt;
                            if (AdvanceSkipHold(ref skipHoldElapsed, udt))
                            {
                                skipped = true;
                                break;
                            }
                        }
                        yield return null;
                    }
                }

                if (skipped)
                {
                    SnapToEndState();
                }
                else
                {
                    if (_cameraFollow != null)
                        _cameraFollow.EndFocusOverride(_returnSmoothTime);

                    if (_fader != null)
                    {
                        float lbDur = _returnSmoothTime > 0f ? _letterboxDuration : 0f;
                        StopLetterboxSlide();
                        if (lbDur > 0f)
                        {
                            _letterboxCoroutine = StartCoroutine(_fader.SlideLetterbox(0f, lbDur));
                            float lbElapsed = 0f;
                            while (lbElapsed < lbDur)
                            {
                                float udt = Time.unscaledDeltaTime;
                                if (Time.timeScale > 0f)
                                {
                                    lbElapsed += udt;
                                    if (AdvanceSkipHold(ref skipHoldElapsed, udt))
                                    {
                                        skipped = true;
                                        SnapToEndState();
                                        break;
                                    }
                                }
                                yield return null;
                            }
                        }
                        else
                        {
                            _fader.SetLetterbox(0f);
                        }
                    }

                    if (!skipped && _returnSmoothTime > 0f)
                    {
                        float settle = Mathf.Max(0f, _returnSmoothTime - _letterboxDuration + 0.15f);
                        float waited = 0f;
                        while (waited < settle)
                        {
                            float udt = Time.unscaledDeltaTime;
                            if (Time.timeScale > 0f)
                            {
                                waited += udt;
                                if (AdvanceSkipHold(ref skipHoldElapsed, udt))
                                {
                                    SnapToEndState();
                                    break;
                                }
                            }
                            yield return null;
                        }
                    }
                }
            }
            finally
            {
                StopLetterboxSlide();
                if (_fader != null && _fader.LetterboxAmount > 0.001f)
                    _fader.SetLetterbox(0f);
                if (_cameraFollow != null && _cameraFollow.IsFocusOverrideActive)
                    _cameraFollow.EndFocusOverride(0f);

                if (_run == null || _run.IsPlaying)
                    RestoreHud();
                else
                    ReleaseMinimapLock();

                if (_player != null)
                {
                    _player.RestorePlayerControlAndPhysics();
                    if (_playerHealth == null || _playerHealth.IsAlive)
                        _player.GrantBriefInvulnerability(PostCutsceneGraceSeconds);
                }

                if (_inscription != null)
                    _inscription.Unlock();

                _isPlaying = false;
                _activeCoroutine = null;
            }
        }

        private bool AdvanceSkipHold(ref float skipHoldElapsed, float unscaledDt)
        {
            bool held = _player != null &&
                        _player.Context != null &&
                        _player.Context.Input != null &&
                        _player.Context.Input.IsSkipHeld;
            if (!held)
            {
                skipHoldElapsed = 0f;
                return false;
            }

            skipHoldElapsed += Mathf.Max(0f, unscaledDt);
            return skipHoldElapsed >= SkipHoldSeconds;
        }

        private void SnapToEndState()
        {
            StopLetterboxSlide();
            if (_player != null)
            {
                Vector3 pos = _player.transform.position;
                _player.TeleportTo(new Vector2(_walkTargetX, pos.y), 1);
                Physics2D.SyncTransforms();
            }

            if (_fader != null)
                _fader.SetLetterbox(0f);

            if (_cameraFollow != null)
            {
                if (_cameraFollow.IsFocusOverrideActive)
                    _cameraFollow.EndFocusOverride(0f);
                _cameraFollow.SnapToTarget();
            }

            // Stop scheduled/playing intro cleanly before starting the steady loop so skip never overlaps both tracks.
            StopAudioFade();
            if (_introAudio != null)
                _introAudio.Stop();
            if (_chamberAudio != null && _chamberAudio.clip != null)
            {
                _chamberAudio.Stop();
                _chamberAudio.loop = true;
                _chamberAudio.volume = _targetAudioVolume;
                _chamberAudio.Play();
            }
        }

        private bool CanTriggerNow()
        {
            if (_hasPlayed || _isPlaying)
                return false;
            if (_run == null || !_run.IsPlaying)
                return false;
            if (_fader != null && _fader.IsTransitioning)
                return false;
            if (_player == null || _player.IsInScriptedSequence)
                return false;
            if (_playerHealth == null || !_playerHealth.IsAlive)
                return false;
            if (_triggerZone == null || _playerCollider == null)
                return false;
            return _triggerZone.bounds.Intersects(_playerCollider.bounds);
        }

        private void CaptureAndHideHud()
        {
            MinimapHud.SetSequenceBlocked(true);
            _minimapLockedBySequence = true;
            if (_gameplayHud != null)
            {
                _hudWasVisible = _gameplayHud.enabled;
                _gameplayHud.enabled = false;
            }
            if (_statsStrip != null)
            {
                _stripWasVisible = _statsStrip.activeSelf;
                _statsStrip.SetActive(false);
            }
        }

        private void RestoreHud()
        {
            ReleaseMinimapLock();
            if (_gameplayHud != null)
                _gameplayHud.enabled = _hudWasVisible;
            if (_statsStrip != null)
                _statsStrip.SetActive(_stripWasVisible);
        }

        private void RestoreStateAfterInterrupt(bool restoreHud)
        {
            _isPlaying = false;
            StopLetterboxSlide();
            if (restoreHud)
                RestoreHud();
            else
                ReleaseMinimapLock();
            if (_fader != null)
                _fader.SetLetterbox(0f);
            if (_cameraFollow != null && _cameraFollow.IsFocusOverrideActive)
                _cameraFollow.EndFocusOverride(0f);
            if (_player != null && _player.IsInScriptedSequence)
            {
                _player.RestorePlayerControlAndPhysics();
                if (_playerHealth == null || _playerHealth.IsAlive)
                    _player.GrantBriefInvulnerability(PostCutsceneGraceSeconds);
            }
        }

        private void ReleaseMinimapLock()
        {
            if (!_minimapLockedBySequence)
                return;
            _minimapLockedBySequence = false;
            MinimapHud.SetSequenceBlocked(false);
        }

        private void StopLetterboxSlide()
        {
            if (_letterboxCoroutine != null)
            {
                StopCoroutine(_letterboxCoroutine);
                _letterboxCoroutine = null;
            }
        }

        private void StartChamberAudioFadeIn()
        {
            // Sample-accurate 2-stage DSP handoff: Intro Reveal (AudioSettings.dspTime) -> Seamless Sanctuary Loop
            if (Application.isPlaying
                && isActiveAndEnabled
                && _introAudio != null
                && _introAudio.clip != null
                && _chamberAudio != null
                && _chamberAudio.clip != null)
            {
                StopAudioFade();
                _introAudio.Stop();
                _chamberAudio.Stop();

                double dspStart = AudioSettings.dspTime + 0.05;
                double introDuration = (double)_introAudio.clip.samples / Mathf.Max(1, _introAudio.clip.frequency);

                _introAudio.loop = false;
                _introAudio.volume = 0f;
                _introAudio.PlayScheduled(dspStart);

                _chamberAudio.loop = true;
                _chamberAudio.volume = 0f;
                _chamberAudio.PlayScheduled(dspStart + introDuration);

                if (_audioFadeInDuration <= 0f)
                {
                    ApplyMusicVolume(_targetAudioVolume, stopAll: false);
                    return;
                }
                _audioFadeCoroutine = StartCoroutine(FadeAudioRoutine(_targetAudioVolume, _audioFadeInDuration, stopAtZero: false));
                return;
            }

            FadeChamberAudio(_targetAudioVolume, _audioFadeInDuration, stopAtZero: false);
        }

        private void ApplyMusicVolume(float volume, bool stopAll)
        {
            if (_chamberAudio != null)
            {
                _chamberAudio.volume = volume;
                if (stopAll && _chamberAudio.isPlaying)
                    _chamberAudio.Stop();
            }
            if (_introAudio != null)
            {
                _introAudio.volume = volume;
                if (stopAll && _introAudio.isPlaying)
                    _introAudio.Stop();
            }
        }

        private void StopAudioFade()
        {
            if (_audioFadeCoroutine != null)
            {
                StopCoroutine(_audioFadeCoroutine);
                _audioFadeCoroutine = null;
            }
        }

        private IEnumerator FadeAudioRoutine(float targetVolume, float duration, bool stopAtZero)
        {
            float startChamber = _chamberAudio != null ? _chamberAudio.volume : 0f;
            float startIntro = _introAudio != null ? _introAudio.volume : 0f;
            float elapsed = 0f;
            while (elapsed < duration && (_chamberAudio != null || _introAudio != null))
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                if (_chamberAudio != null)
                    _chamberAudio.volume = Mathf.Lerp(startChamber, targetVolume, t);
                if (_introAudio != null)
                    _introAudio.volume = Mathf.Lerp(startIntro, targetVolume, t);
                yield return null;
            }
            ApplyMusicVolume(targetVolume, stopAtZero && targetVolume <= 0.001f);
            _audioFadeCoroutine = null;
        }
    }
}
