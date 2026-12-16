using DeadCells.Core;
using UnityEngine;

namespace DeadCells.CameraSystem
{
    /// <summary>
    /// Smooth 2D follow camera with a deadzone, horizontal look-ahead and optional level bounds.
    /// </summary>
    public class CameraFollow2D : MonoBehaviour
    {
        [SerializeField] private Transform _target;

        [Header("Framing")]
        [Tooltip("Offset from the target (units). Y lifts the view above the feet pivot.")]
        [SerializeField] private Vector2 _offset = new Vector2(0f, 1.5f);
        [Tooltip("Half-size of the box the target can move in without moving the camera (units).")]
        [SerializeField] private Vector2 _deadzone = new Vector2(1f, 0.5f);
        [Tooltip("How far ahead of the movement direction the camera looks (units).")]
        [SerializeField] private float _lookAhead = 1.5f;
        [Tooltip("Target speed (units/s) above which look-ahead switches direction.")]
        [SerializeField] private float _lookAheadSpeedThreshold = 0.5f;

        [Header("Smoothing")]
        [SerializeField] private float _smoothTime = 0.15f;
        [SerializeField] private float _lookAheadSmoothTime = 0.4f;

        [Header("Platformer Vertical Latch")]
        [Tooltip("Holds vertical camera anchor steady during routine single jumps and latches on grounded landings or large climbs/drops.")]
        [SerializeField] private bool _enableGroundLatchY = true;
        [Tooltip("Airborne vertical excursion (units) beyond which camera follows high climbs or deep drops.")]
        [SerializeField] private float _airborneFollowThresholdY = 3.2f;
        [Tooltip("Vertical speed threshold (units/s) below which target is considered settled on a ledge/floor.")]
        [SerializeField] private float _groundedSpeedThresholdY = 0.08f;
        [Tooltip("Seconds of settled vertical speed required to latch a new platform height.")]
        [SerializeField] private float _groundedSettleTime = 0.06f;

        [Header("Bounds (optional)")]
        [SerializeField] private bool _useBounds;
        [SerializeField] private Rect _bounds = new Rect(-20f, -5f, 40f, 30f);

        public const float DefaultBlinkDisplacementUnlockUnits = 1.8f;
        private const float ShakePerlinFrequencyHz = 28f;
        private const float MaxUnscaledStepSeconds = 0.05f;

        private static float s_screenShakeScale = 1f;

        /// <summary>
        /// Global accessibility multiplier [0..1] applied to both Screen Shake and directional Camera Punch.
        /// </summary>
        public static float ScreenShakeScale
        {
            get => s_screenShakeScale;
            set => s_screenShakeScale = Mathf.Clamp01(value);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_screenShakeScale = 1f;

        private Camera _camera;
        private Rigidbody2D _targetBody;
        private Vector2 _focus;
        private float _latchedFocusY;
        private float _groundedSettleTimer;
        private bool _hasExplicitGroundedState;
        private bool _explicitGrounded;
        private Vector2 _lastTargetPosition;
        private float _lookAheadCurrent;
        private float _lookAheadVelocity;
        private Vector3 _velocity;
        private Vector3 _basePosition;
        private float _shakeAmplitude;
        private float _shakeDuration;
        private float _shakeRemaining;
        private float _shakeNoiseClock;
        private float _shakeSeedX = 13.37f;
        private float _shakeSeedY = 41.73f;
        private bool _shakeJustTriggered;
        private float _shakeUntil = -1f; // Legacy reflection probe compatibility (LevelRunTests).
        private Vector2 _punchDir;
        private float _punchAmplitude;
        private float _punchDuration;
        private float _punchRemaining;
        private bool _punchJustTriggered;
        private float _defaultOrthoSize;
        private float _targetOrthoSize;
        private float _orthoVelocity;
        private float _combatOrthoMultiplier = 1f;
        private float _combatOrthoSmoothTime = 0.45f;
        private float? _combatLookAheadOverride;
        private float? _combatLookAheadSmoothTimeOverride;
        private float _blinkHysteresisRemaining;
        private float _blinkHysteresisUnlockDistance;
        private float _blinkHysteresisAnchorX;
        private bool _hasBlinkHysteresisAnchor;
        private Transform _secondaryFramingTarget;
        private float _secondaryFramingWeight = 0.22f;
        private float _secondaryFramingMaxBias = 1.25f;
        private float _secondaryFramingMaxSeparation = 16.0f;
        private bool _focusOverrideActive;
        private Vector2 _focusOverrideTarget;
        private float _overrideSmoothTime = 1.2f;
        private bool _bypassBoundsDuringOverride;
        private bool _isReturningFromOverride;
        private float _returnSmoothTime = 0.6f;

        public bool IsFocusOverrideActive => _focusOverrideActive;
        public bool UseBounds => _useBounds;
        public Rect CurrentBounds => _bounds;
        public float CombatOrthoMultiplier => _combatOrthoMultiplier;
        public bool IsBlinkHysteresisActive => _blinkHysteresisRemaining > 0f;
        public float EffectiveLookAhead => _combatLookAheadOverride ?? _lookAhead;
        public Transform DualFramingSecondaryTarget => _secondaryFramingTarget;
        public float CurrentShakeAmplitude
        {
            get
            {
                if (s_screenShakeScale <= 0f || _shakeRemaining <= 0f || _shakeDuration <= 0f)
                    return 0f;
                float n = Mathf.Clamp01(_shakeRemaining / _shakeDuration);
                return _shakeAmplitude * n * n * s_screenShakeScale;
            }
        }
        public bool EnableGroundLatchY
        {
            get => _enableGroundLatchY;
            set => _enableGroundLatchY = value;
        }

        public void SetTargetGrounded(bool isGrounded)
        {
            _hasExplicitGroundedState = true;
            _explicitGrounded = isGrounded;
        }

        public void ClearExplicitGroundedState() => _hasExplicitGroundedState = false;

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _basePosition = transform.position;
            _defaultOrthoSize = _camera != null ? _camera.orthographicSize : 7f;
            _targetOrthoSize = _defaultOrthoSize;
        }

        private void Start()
        {
            if (_target == null)
                return;
            _targetBody = _target.GetComponent<Rigidbody2D>();
            _focus = (Vector2)_target.position + _offset;
            _latchedFocusY = _focus.y;
            _groundedSettleTimer = 0f;
            _lastTargetPosition = _target.position;
            transform.position = new Vector3(_focus.x, _focus.y, transform.position.z);
            _basePosition = transform.position;
        }

        private void LateUpdate()
        {
            if (MenuPauseState.IsPaused)
            {
                StepCamera(0f, 0f, isMenuPaused: true);
                return;
            }

            float unscaledDt = Mathf.Min(Mathf.Max(0f, Time.unscaledDeltaTime), MaxUnscaledStepSeconds);
            float fxDt = (_shakeJustTriggered || _punchJustTriggered) ? 0f : unscaledDt;
            _shakeJustTriggered = false;
            _punchJustTriggered = false;

            bool isCombatOrthoPunching = _camera != null &&
                _camera.orthographic &&
                _defaultOrthoSize > 0f &&
                Mathf.Abs(_camera.orthographicSize - (_defaultOrthoSize * _combatOrthoMultiplier)) > 0.001f &&
                Time.timeScale > 0f &&
                Time.timeScale < 0.999f;

            float moveDt = (_focusOverrideActive || _isReturningFromOverride || isCombatOrthoPunching)
                ? unscaledDt
                : Time.deltaTime;

            StepCamera(moveDt, fxDt, isMenuPaused: false);
        }

        public void SetBounds(bool useBounds, Rect bounds)
        {
            _useBounds = useBounds;
            _bounds = bounds;
        }

        public void SetCombatOrthoMultiplier(float multiplier, float smoothTime)
        {
            if (!this)
                return;

            if (_camera == null)
                _camera = GetComponent<Camera>();
            if (_defaultOrthoSize <= 0f)
                _defaultOrthoSize = _camera != null ? _camera.orthographicSize : 7f;

            _combatOrthoMultiplier = float.IsNaN(multiplier) ? 1f : Mathf.Max(0.1f, multiplier);
            _combatOrthoSmoothTime = Mathf.Max(0f, smoothTime);

            if (_combatOrthoSmoothTime <= 0f && !_focusOverrideActive && _camera != null && _camera.orthographic && _defaultOrthoSize > 0f)
            {
                _camera.orthographicSize = _defaultOrthoSize * _combatOrthoMultiplier;
                _orthoVelocity = 0f;
            }
        }

        public void SetCombatLookAheadOverride(float? lookAheadUnits, float? smoothTime = null)
        {
            _combatLookAheadOverride = lookAheadUnits.HasValue && !float.IsNaN(lookAheadUnits.Value)
                ? Mathf.Max(0f, lookAheadUnits.Value)
                : (float?)null;
            _combatLookAheadSmoothTimeOverride = smoothTime.HasValue && !float.IsNaN(smoothTime.Value)
                ? Mathf.Max(0.01f, smoothTime.Value)
                : (float?)null;
        }

        public void SetDualFramingSecondaryTarget(
            Transform target,
            float weight = 0.22f,
            float maxBiasUnits = 1.25f,
            float maxSeparationUnits = 16.0f)
        {
            _secondaryFramingTarget = target;
            _secondaryFramingWeight = float.IsNaN(weight) ? 0f : Mathf.Clamp01(weight);
            _secondaryFramingMaxBias = float.IsNaN(maxBiasUnits) ? 0f : Mathf.Max(0f, maxBiasUnits);
            _secondaryFramingMaxSeparation = float.IsNaN(maxSeparationUnits) ? 0f : Mathf.Max(0f, maxSeparationUnits);
        }

        public void NotifyBossBlinkHysteresis(float durationSeconds) =>
            NotifyBossBlinkHysteresis(durationSeconds, 0f);

        public void NotifyBossBlinkHysteresis(float durationSeconds, float displacementUnlockUnits)
        {
            if (float.IsNaN(durationSeconds) || durationSeconds <= 0f)
                return;

            _blinkHysteresisRemaining = Mathf.Max(_blinkHysteresisRemaining, durationSeconds);
            _blinkHysteresisUnlockDistance = (!float.IsNaN(displacementUnlockUnits) && displacementUnlockUnits > 0f)
                ? displacementUnlockUnits
                : 0f;
            if (_target != null)
            {
                _blinkHysteresisAnchorX = _target.position.x;
                _hasBlinkHysteresisAnchor = true;
            }
            else
            {
                _hasBlinkHysteresisAnchor = false;
            }
        }

        public void BeginFocusOverride(Vector2 worldTarget, float smoothTime, float? targetOrthoSize = null, bool bypassBounds = false)
        {
            if (_camera == null)
                _camera = GetComponent<Camera>();
            if (_defaultOrthoSize <= 0f && _camera != null)
                _defaultOrthoSize = _camera.orthographicSize;

            _focusOverrideActive = true;
            _isReturningFromOverride = false;
            _focusOverrideTarget = worldTarget;
            _overrideSmoothTime = Mathf.Max(0.01f, smoothTime);
            _targetOrthoSize = targetOrthoSize ?? _defaultOrthoSize;
            _bypassBoundsDuringOverride = bypassBounds;
        }

        public void EndFocusOverride(float returnSmoothTime = -1f)
        {
            if (_camera == null)
                _camera = GetComponent<Camera>();
            _focusOverrideActive = false;
            _bypassBoundsDuringOverride = false;
            float restoredOrtho = _defaultOrthoSize * _combatOrthoMultiplier;
            _targetOrthoSize = restoredOrtho;
            _isReturningFromOverride = returnSmoothTime > 0f;
            _returnSmoothTime = returnSmoothTime > 0f ? returnSmoothTime : _smoothTime;
            if (returnSmoothTime == 0f && _camera != null && _camera.orthographic && restoredOrtho > 0f)
            {
                _camera.orthographicSize = restoredOrtho;
                _orthoVelocity = 0f;
            }
            if (_target != null)
            {
                _targetBody = _target.GetComponent<Rigidbody2D>();
                _focus = (Vector2)_target.position + _offset;
                _latchedFocusY = _focus.y;
                _groundedSettleTimer = 0f;
                _lastTargetPosition = _target.position;
                _lookAheadCurrent = 0f;
                _lookAheadVelocity = 0f;
            }
            _blinkHysteresisRemaining = 0f;
            _blinkHysteresisUnlockDistance = 0f;
            _hasBlinkHysteresisAnchor = false;
        }

        public void StepCamera(float deltaTime) => StepCamera(deltaTime, deltaTime, false);

        public void StepCamera(float deltaTime, float unscaledFxDt, bool isMenuPaused)
        {
            if (_camera == null)
                _camera = GetComponent<Camera>();
            if (isMenuPaused)
                return;

            _shakeJustTriggered = false;
            _punchJustTriggered = false;
            AdvanceFxTimers(unscaledFxDt);

            if (deltaTime <= 0f)
            {
                // Still apply unscaled Shake and Punch offsets while HitStop freezes scaled deltaTime.
                transform.position = _basePosition + ShakeOffset() + PunchOffset();
                return;
            }
            if (!_focusOverrideActive && _target == null)
                return;

            float activeSmooth;
            Vector3 desired;
            if (_focusOverrideActive)
            {
                activeSmooth = _overrideSmoothTime;
                DampOrthoSize(_targetOrthoSize, activeSmooth, deltaTime);
                desired = new Vector3(_focusOverrideTarget.x, _focusOverrideTarget.y, transform.position.z);
                if (_useBounds && !_bypassBoundsDuringOverride)
                    desired = ClampToBounds(desired);
            }
            else
            {
                Vector2 targetPos = (Vector2)_target.position + _offset;
                if (_targetBody == null && _target != null)
                    _targetBody = _target.GetComponent<Rigidbody2D>();

                // Horizontal deadzone: move focus X only by how far target leaves the box.
                Vector2 delta = targetPos - _focus;
                if (Mathf.Abs(delta.x) > _deadzone.x)
                    _focus.x += delta.x - Mathf.Sign(delta.x) * _deadzone.x;

                if (_enableGroundLatchY)
                {
                    float inferredSpeedY = _targetBody != null
                        ? _targetBody.linearVelocity.y
                        : (_target.position.y - _lastTargetPosition.y) / Mathf.Max(deltaTime, 0.0001f);
                    bool isGrounded = _hasExplicitGroundedState
                        ? _explicitGrounded
                        : Mathf.Abs(inferredSpeedY) <= _groundedSpeedThresholdY;

                    if (isGrounded)
                    {
                        _groundedSettleTimer += deltaTime;
                        if (_groundedSettleTimer >= _groundedSettleTime)
                            _latchedFocusY = targetPos.y;
                    }
                    else
                    {
                        _groundedSettleTimer = 0f;
                    }

                    float desiredFocusY = _latchedFocusY;
                    float excursionY = targetPos.y - _latchedFocusY;
                    if (Mathf.Abs(excursionY) > _airborneFollowThresholdY)
                        desiredFocusY = targetPos.y - Mathf.Sign(excursionY) * _airborneFollowThresholdY;

                    float dy = desiredFocusY - _focus.y;
                    if (Mathf.Abs(dy) > _deadzone.y)
                        _focus.y += dy - Mathf.Sign(dy) * _deadzone.y;
                    else if (isGrounded && _groundedSettleTimer >= _groundedSettleTime)
                        _focus.y = Mathf.MoveTowards(_focus.y, _latchedFocusY, Mathf.Max(4f, Mathf.Abs(dy) * 8f) * deltaTime);
                }
                else if (Mathf.Abs(delta.y) > _deadzone.y)
                {
                    _focus.y += delta.y - Mathf.Sign(delta.y) * _deadzone.y;
                }

                float speedX = (_target.position.x - _lastTargetPosition.x) / Mathf.Max(deltaTime, 0.0001f);
                _lastTargetPosition = _target.position;
                if (_blinkHysteresisRemaining > 0f &&
                    _blinkHysteresisUnlockDistance > 0f &&
                    _hasBlinkHysteresisAnchor &&
                    Mathf.Abs(_target.position.x - _blinkHysteresisAnchorX) >= _blinkHysteresisUnlockDistance)
                {
                    _blinkHysteresisRemaining = 0f;
                    _blinkHysteresisUnlockDistance = 0f;
                    _hasBlinkHysteresisAnchor = false;
                }

                float effectiveLookAhead = _combatLookAheadOverride ?? _lookAhead;
                float effectiveLookAheadSmoothTime = _combatLookAheadSmoothTimeOverride ?? _lookAheadSmoothTime;
                float lookAheadGoal;
                if (_blinkHysteresisRemaining > 0f)
                {
                    _blinkHysteresisRemaining = Mathf.Max(0f, _blinkHysteresisRemaining - deltaTime);
                    if (_blinkHysteresisRemaining <= 0f)
                    {
                        _blinkHysteresisUnlockDistance = 0f;
                        _hasBlinkHysteresisAnchor = false;
                    }
                    lookAheadGoal = _lookAheadCurrent;
                    _lookAheadVelocity = 0f;
                }
                else
                {
                    lookAheadGoal = Mathf.Abs(speedX) > _lookAheadSpeedThreshold
                        ? Mathf.Sign(speedX) * effectiveLookAhead
                        : Mathf.Clamp(_lookAheadCurrent, -effectiveLookAhead, effectiveLookAhead);
                }
                _lookAheadCurrent = Mathf.SmoothDamp(_lookAheadCurrent, lookAheadGoal, ref _lookAheadVelocity, effectiveLookAheadSmoothTime, Mathf.Infinity, deltaTime);

                activeSmooth = _isReturningFromOverride ? _returnSmoothTime : _smoothTime;
                float combatTargetOrtho = _defaultOrthoSize * _combatOrthoMultiplier;
                float orthoSmooth = _isReturningFromOverride ? _returnSmoothTime : (_combatOrthoSmoothTime > 0f ? _combatOrthoSmoothTime : _smoothTime);
                DampOrthoSize(combatTargetOrtho, orthoSmooth, deltaTime);

                float dualBiasX = 0f;
                if (_secondaryFramingTarget != null &&
                    _secondaryFramingTarget.gameObject.activeInHierarchy &&
                    _secondaryFramingWeight > 0f &&
                    _secondaryFramingMaxBias > 0f)
                {
                    float dx = _secondaryFramingTarget.position.x - _target.position.x;
                    float dist = Vector2.Distance(_secondaryFramingTarget.position, _target.position);
                    if (_secondaryFramingMaxSeparation <= 0f || dist <= _secondaryFramingMaxSeparation)
                        dualBiasX = Mathf.Clamp(dx * _secondaryFramingWeight, -_secondaryFramingMaxBias, _secondaryFramingMaxBias);
                }

                desired = new Vector3(_focus.x + _lookAheadCurrent + dualBiasX, _focus.y, transform.position.z);
                if (_useBounds)
                    desired = ClampToBounds(desired);
            }

            _basePosition = Vector3.SmoothDamp(_basePosition, desired, ref _velocity, activeSmooth, Mathf.Infinity, deltaTime);
            transform.position = _basePosition + ShakeOffset() + PunchOffset();

            if (_isReturningFromOverride &&
                (_basePosition - desired).sqrMagnitude < 0.0025f &&
                (_camera == null || Mathf.Abs(_camera.orthographicSize - (_defaultOrthoSize * _combatOrthoMultiplier)) < 0.01f))
            {
                _isReturningFromOverride = false;
            }
        }

        private void DampOrthoSize(float targetSize, float smoothTime, float deltaTime)
        {
            if (_camera == null || !_camera.orthographic || targetSize <= 0f)
                return;
            if (smoothTime <= 0f || Mathf.Abs(_camera.orthographicSize - targetSize) <= 0.001f)
            {
                _camera.orthographicSize = targetSize;
                _orthoVelocity = 0f;
                return;
            }
            _camera.orthographicSize = Mathf.SmoothDamp(_camera.orthographicSize, targetSize, ref _orthoVelocity, smoothTime, Mathf.Infinity, deltaTime);
        }

        /// <summary>
        /// Immediately warps the camera to the target focus + offset (clamped to bounds if enabled)
        /// and resets SmoothDamp/look-ahead state so long-distance teleports have zero lag.
        /// </summary>
        public void SnapToTarget()
        {
            if (_target == null)
                return;
            if (_camera == null)
                _camera = GetComponent<Camera>();
            _targetBody = _target.GetComponent<Rigidbody2D>();
            _focus = (Vector2)_target.position + _offset;
            _latchedFocusY = _focus.y;
            _groundedSettleTimer = 0f;
            _lastTargetPosition = _target.position;
            _lookAheadCurrent = 0f;
            _lookAheadVelocity = 0f;
            _blinkHysteresisRemaining = 0f;
            _blinkHysteresisUnlockDistance = 0f;
            _hasBlinkHysteresisAnchor = false;
            _velocity = Vector3.zero;
            var desired = new Vector3(_focus.x, _focus.y, transform.position.z);
            if (_useBounds && _camera != null)
                desired = ClampToBounds(desired);
            _basePosition = desired;
            transform.position = _basePosition + ShakeOffset() + PunchOffset();
        }

        public Vector3 CurrentPunchOffset => PunchOffset();

        /// <summary>
        /// Perlin 28 Hz Trauma-squared screen shake advancing strictly via unscaledFxDt (pause-freezable,
        /// active during combat HitStop). A stronger request replaces a weaker one in progress.
        /// </summary>
        public void Shake(float amplitude, float duration)
        {
            if (float.IsNaN(amplitude) || float.IsNaN(duration) || amplitude <= 0f || duration <= 0f)
                return;
            float currentAmp = _shakeRemaining > 0f && _shakeDuration > 0f
                ? _shakeAmplitude * Mathf.Pow(Mathf.Clamp01(_shakeRemaining / _shakeDuration), 2f)
                : 0f;
            if (amplitude < currentAmp)
                return;
            _shakeAmplitude = amplitude;
            _shakeDuration = duration;
            _shakeRemaining = duration;
            _shakeUntil = Time.unscaledTime + duration;
            _shakeJustTriggered = true;
            _shakeSeedX = 13.37f + Random.Range(0f, 97.5f);
            _shakeSeedY = 41.73f + Random.Range(0f, 97.5f);
        }

        /// <summary>
        /// Directional kick decaying quadratically over unscaledFxDt so impacts have directional punch.
        /// </summary>
        public void Punch(Vector2 direction, float amplitude, float duration)
        {
            if (float.IsNaN(amplitude) || float.IsNaN(duration) || duration <= 0f || amplitude <= 0f || direction.sqrMagnitude < 0.0001f)
                return;
            float currentAmp = _punchRemaining > 0f && _punchDuration > 0f
                ? _punchAmplitude * Mathf.Pow(Mathf.Clamp01(_punchRemaining / _punchDuration), 2f)
                : 0f;
            if (amplitude < currentAmp)
                return;
            _punchDir = direction.normalized;
            _punchAmplitude = amplitude;
            _punchDuration = duration;
            _punchRemaining = duration;
            _punchJustTriggered = true;
        }

        private void AdvanceFxTimers(float unscaledFxDt)
        {
            float dt = Mathf.Max(0f, unscaledFxDt);
            if (dt <= 0f)
                return;

            if (_shakeRemaining > 0f)
            {
                _shakeNoiseClock += dt;
                _shakeRemaining = Mathf.Max(0f, _shakeRemaining - dt);
                if (_shakeRemaining <= 0f)
                    _shakeUntil = -1f;
            }

            if (_punchRemaining > 0f)
                _punchRemaining = Mathf.Max(0f, _punchRemaining - dt);
        }

        private Vector3 PunchOffset()
        {
            if (s_screenShakeScale <= 0f || _punchRemaining <= 0f || _punchDuration <= 0f)
                return Vector3.zero;
            float n = Mathf.Clamp01(_punchRemaining / _punchDuration);
            float falloff = n * n;
            return new Vector3(_punchDir.x, _punchDir.y, 0f) * (_punchAmplitude * falloff * s_screenShakeScale);
        }

        private Vector3 ShakeOffset()
        {
            float amp = CurrentShakeAmplitude;
            if (amp <= 0f)
                return Vector3.zero;
            float sample = _shakeNoiseClock * ShakePerlinFrequencyHz;
            float nx = Mathf.PerlinNoise(sample + _shakeSeedX, 7.19f) * 2f - 1f;
            float ny = Mathf.PerlinNoise(sample + _shakeSeedY, 29.43f) * 2f - 1f;
            if (nx * nx + ny * ny < 0.0001f)
                nx = 0.5f;
            return new Vector3(nx * amp, ny * amp, 0f);
        }

        private Vector3 ClampToBounds(Vector3 position)
        {
            float halfHeight = _camera.orthographicSize;
            float halfWidth = halfHeight * _camera.aspect;
            position.x = Mathf.Clamp(position.x, _bounds.xMin + halfWidth, Mathf.Max(_bounds.xMin + halfWidth, _bounds.xMax - halfWidth));
            position.y = Mathf.Clamp(position.y, _bounds.yMin + halfHeight, Mathf.Max(_bounds.yMin + halfHeight, _bounds.yMax - halfHeight));
            return position;
        }

        private void OnDrawGizmosSelected()
        {
            if (_target == null)
                return;
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireCube((Vector2)_target.position + _offset, _deadzone * 2f);
            if (_useBounds)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawWireCube(_bounds.center, _bounds.size);
            }
        }
    }
}
