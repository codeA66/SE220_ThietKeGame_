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
        private float _shakeUntil = -1f;
        private Vector2 _punchDir;
        private float _punchAmplitude;
        private float _punchDuration;
        private float _punchUntil = -1f;
        private float _defaultOrthoSize;
        private float _targetOrthoSize;
        private float _orthoVelocity;
        private float _combatOrthoMultiplier = 1f;
        private float _combatOrthoSmoothTime = 0.45f;
        private float _blinkHysteresisRemaining;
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

        private void LateUpdate() => StepCamera(Time.deltaTime);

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

        public void NotifyBossBlinkHysteresis(float durationSeconds)
        {
            if (float.IsNaN(durationSeconds) || durationSeconds <= 0f)
                return;

            _blinkHysteresisRemaining = Mathf.Max(_blinkHysteresisRemaining, durationSeconds);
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
        }

        public void StepCamera(float deltaTime)
        {
            if (_camera == null)
                _camera = GetComponent<Camera>();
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
                float lookAheadGoal;
                if (_blinkHysteresisRemaining > 0f)
                {
                    _blinkHysteresisRemaining = Mathf.Max(0f, _blinkHysteresisRemaining - deltaTime);
                    lookAheadGoal = _lookAheadCurrent;
                    _lookAheadVelocity = 0f;
                }
                else
                {
                    lookAheadGoal = Mathf.Abs(speedX) > _lookAheadSpeedThreshold ? Mathf.Sign(speedX) * _lookAhead : _lookAheadCurrent;
                }
                _lookAheadCurrent = Mathf.SmoothDamp(_lookAheadCurrent, lookAheadGoal, ref _lookAheadVelocity, _lookAheadSmoothTime, Mathf.Infinity, deltaTime);

                activeSmooth = _isReturningFromOverride ? _returnSmoothTime : _smoothTime;
                float combatTargetOrtho = _defaultOrthoSize * _combatOrthoMultiplier;
                float orthoSmooth = _isReturningFromOverride ? _returnSmoothTime : (_combatOrthoSmoothTime > 0f ? _combatOrthoSmoothTime : _smoothTime);
                DampOrthoSize(combatTargetOrtho, orthoSmooth, deltaTime);

                desired = new Vector3(_focus.x + _lookAheadCurrent, _focus.y, transform.position.z);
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
            _velocity = Vector3.zero;
            var desired = new Vector3(_focus.x, _focus.y, transform.position.z);
            if (_useBounds && _camera != null)
                desired = ClampToBounds(desired);
            _basePosition = desired;
            transform.position = _basePosition + ShakeOffset() + PunchOffset();
        }

        public Vector3 CurrentPunchOffset => PunchOffset();

        /// <summary>
        /// Random jitter that decays linearly over the duration. Uses unscaled time so it still plays
        /// during hit-stop. A stronger request replaces a weaker one in progress.
        /// </summary>
        public void Shake(float amplitude, float duration)
        {
            float remaining = _shakeUntil - Time.unscaledTime;
            float currentAmp = remaining > 0f && _shakeDuration > 0f ? _shakeAmplitude * remaining / _shakeDuration : 0f;
            if (amplitude < currentAmp || duration <= 0f)
                return;
            _shakeAmplitude = amplitude;
            _shakeDuration = duration;
            _shakeUntil = Time.unscaledTime + duration;
        }

        /// <summary>
        /// Directional kick decaying quadratically over unscaled time so impacts have directional punch.
        /// </summary>
        public void Punch(Vector2 direction, float amplitude, float duration)
        {
            if (duration <= 0f || amplitude <= 0f || direction.sqrMagnitude < 0.0001f)
                return;
            float remaining = _punchUntil - Time.unscaledTime;
            float currentAmp = remaining > 0f && _punchDuration > 0f
                ? _punchAmplitude * Mathf.Pow(Mathf.Clamp01(remaining / _punchDuration), 2f)
                : 0f;
            if (amplitude < currentAmp)
                return;
            _punchDir = direction.normalized;
            _punchAmplitude = amplitude;
            _punchDuration = duration;
            _punchUntil = Time.unscaledTime + duration;
        }

        private Vector3 PunchOffset()
        {
            if (s_screenShakeScale <= 0f)
                return Vector3.zero;
            float remaining = _punchUntil - Time.unscaledTime;
            if (remaining <= 0f || _punchDuration <= 0f)
                return Vector3.zero;
            float t = 1f - Mathf.Clamp01(remaining / _punchDuration);
            float falloff = (1f - t) * (1f - t);
            return new Vector3(_punchDir.x, _punchDir.y, 0f) * (_punchAmplitude * falloff * s_screenShakeScale);
        }

        private Vector3 ShakeOffset()
        {
            if (s_screenShakeScale <= 0f)
                return Vector3.zero;
            float remaining = _shakeUntil - Time.unscaledTime;
            if (remaining <= 0f)
                return Vector3.zero;
            float amp = (_shakeAmplitude * remaining / _shakeDuration) * s_screenShakeScale;
            return new Vector3(Random.Range(-amp, amp), Random.Range(-amp, amp), 0f);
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
