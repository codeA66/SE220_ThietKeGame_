using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Orbiting stolen soul orb sub-entity (SoulOrb in Death.hx:3462-3560).
    /// Eases from (heroHead.x, heroHead.y - 0.5625u) over 1.5s into a 2.25u orbit at 3.0 rad/s (60 Hz exact),
    /// then accelerates to 12.0 rad/s on BeginSpiral while smoothly lerping its orbit center from bossCenter
    /// into chestAnchor (Bip001 Spine2) via spiralLerp = Clamp01(1 - curRadius / orbitRadius).
    /// Implements ISoulOrbVisual for DeathSoulTracker and standalone Transform-based APIs with zero Time.time dependency.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SoulOrbEntity : MonoBehaviour, ISoulOrbVisual
    {
        public const float DefaultOrbitRadiusUnits = 2.25f;
        public const float DefaultNormalAngularSpeedRadPerSec = 3.0f;
        public const float DefaultSpiralAngularSpeedRadPerSec = 12.0f;
        public const float DefaultEaseDurationSeconds = 1.5f;
        public const float DefaultSpawnDropUnits = 18f / 32f; // 0.5625u (+18 px down in Death.hx:3463)
        public const float DefaultNormalTrailTimeSeconds = 0.28f;
        public const float DefaultSpiralTrailTimeSeconds = 0.45f;

        [Header("Spectral Halo & Trail")]
        [SerializeField] private Transform _orbHaloTransform;
        [SerializeField] private TrailRenderer _trailRenderer;
        [SerializeField, Min(0.05f)] private float _normalTrailTimeSeconds = DefaultNormalTrailTimeSeconds;
        [SerializeField, Min(0.05f)] private float _spiralTrailTimeSeconds = DefaultSpiralTrailTimeSeconds;

        private Transform _bossCenter;
        private Transform _chestAnchor;
        private Vector2 _lastBossCenterPos;
        private Vector2 _spawnPos;
        private Vector2 _position;
        private Vector3 _haloBaseScale = Vector3.one;
        private bool _hasHaloBaseScale;
        private float _haloPulseElapsed;

        private float _angleOffsetRad;
        private float _phaseAngleRad;
        private float _orbitRadius = DefaultOrbitRadiusUnits;
        private float _currentRadius = DefaultOrbitRadiusUnits;
        private float _normalAngularSpeedRadPerSec = DefaultNormalAngularSpeedRadPerSec;
        private float _spiralAngularSpeedRadPerSec = DefaultSpiralAngularSpeedRadPerSec;
        private float _currentAngularSpeedRadPerSec = DefaultNormalAngularSpeedRadPerSec;
        private float _easeDurationSeconds = DefaultEaseDurationSeconds;
        private float _easeElapsed;
        private float _initPosRatio;

        private bool _isEasedIn;
        private bool _isSpiraling;
        private float _spiralDurationSeconds = 4.0f;
        private float _spiralElapsed;
        private float _spiralStartRadius = DefaultOrbitRadiusUnits;
        private bool _initialized;

        public bool AutoTickInUnityLifecycle { get; set; } = true;

        public GameObject GameObject => gameObject;
        public Vector2 Position => _position;
        public Vector2 SpawnPosition => _spawnPos;
        public float OrbitRadius => _orbitRadius;
        public float CurrentRadius => _currentRadius;
        public float CurrentAngularSpeedRadPerSec => _currentAngularSpeedRadPerSec;
        public float CurrentAngleRad => _phaseAngleRad + _angleOffsetRad;
        public float SpiralLerpRatio => _orbitRadius > 1e-4f
            ? Mathf.Clamp01(1f - (_currentRadius / _orbitRadius))
            : (_isSpiraling ? 1f : 0f);
        public bool IsSpiraling => _isSpiraling;
        public bool IsEasedIn => _isEasedIn;

        /// <summary>
        /// Standalone initialization matching Death.hx:3462-3479.
        /// Applies the +18 px (0.5625u) downward spawn drop from heroHeadStart.
        /// </summary>
        public void Initialize(
            Transform bossCenter,
            Vector2 heroHeadStart,
            float angleOffsetRad,
            float orbitRadius,
            float angularSpeedRadPerSec,
            float easeDurationSeconds = DefaultEaseDurationSeconds,
            float spiralAngularSpeedRadPerSec = DefaultSpiralAngularSpeedRadPerSec)
        {
            _bossCenter = bossCenter;
            _chestAnchor = null;
            _lastBossCenterPos = bossCenter != null ? (Vector2)bossCenter.position : heroHeadStart;
            Vector2 droppedSpawn = new Vector2(heroHeadStart.x, heroHeadStart.y - DefaultSpawnDropUnits);

            SetupCore(
                spawnPos: droppedSpawn,
                bossCenterPos: _lastBossCenterPos,
                angleOffsetRad: angleOffsetRad,
                orbitRadius: orbitRadius,
                normalAngularSpeed: angularSpeedRadPerSec,
                spiralAngularSpeed: spiralAngularSpeedRadPerSec,
                easeDurationSeconds: easeDurationSeconds);
        }

        /// <summary>
        /// ISoulOrbVisual entry point called by DeathSoulTracker.StealSoul.
        /// Note: DeathSoulTracker already applied OrbSpawnDropUnits to spawnPos — do NOT double-drop.
        /// </summary>
        public void ConfigureOrb(
            int slotIndex,
            int totalSlots,
            Vector2 spawnPos,
            Vector2 bossCenterPos,
            BossDeathData data)
        {
            _bossCenter = null;
            _chestAnchor = null;
            AutoTickInUnityLifecycle = false;

            float orbitRadius = data != null ? data.Ultimate.OrbOrbitUnits : DefaultOrbitRadiusUnits;
            float normalSpeed = data != null
                ? data.Ultimate.OrbNormalAngularSpeedRadPerSec
                : DefaultNormalAngularSpeedRadPerSec;
            float spiralSpeed = data != null
                ? data.Ultimate.OrbSpiralAngularSpeedRadPerSec
                : DefaultSpiralAngularSpeedRadPerSec;
            float easeDuration = data != null
                ? data.Ultimate.OrbEaseDurationSeconds
                : DefaultEaseDurationSeconds;

            float angleOffset = ComputeSlotAngleRad(slotIndex, totalSlots);
            SetupCore(
                spawnPos: spawnPos,
                bossCenterPos: bossCenterPos,
                angleOffsetRad: angleOffset,
                orbitRadius: orbitRadius,
                normalAngularSpeed: normalSpeed,
                spiralAngularSpeed: spiralSpeed,
                easeDurationSeconds: easeDuration);
        }

        public void UpdateSlotCount(int slotIndex, int totalSlots)
        {
            _angleOffsetRad = ComputeSlotAngleRad(slotIndex, totalSlots);
        }

        public void SetPhaseAngle(float phaseAngleRad)
        {
            _phaseAngleRad = phaseAngleRad;
        }

        public void BeginSpiral(float spiralDurationSeconds)
        {
            _isSpiraling = true;
            _spiralDurationSeconds = Mathf.Max(0.01f, spiralDurationSeconds);
            _spiralElapsed = 0f;
            _spiralStartRadius = _currentRadius;
            _currentAngularSpeedRadPerSec = _spiralAngularSpeedRadPerSec;
            ApplyTrailTime(_spiralTrailTimeSeconds);
        }

        public void BeginSpiral(Transform chestAnchor, float duration)
        {
            _chestAnchor = chestAnchor;
            BeginSpiral(duration);
        }

        private void Awake()
        {
            CacheHaloScale();
        }

        private void Update()
        {
            if (AutoTickInUnityLifecycle && _initialized)
            {
                Tick(Time.deltaTime);
            }
            else if (_orbHaloTransform != null)
            {
                StepHaloPulse(Time.deltaTime);
            }
        }

        public void Tick(float dt)
        {
            Vector2 bossPos = _bossCenter != null ? (Vector2)_bossCenter.position : _lastBossCenterPos;
            Vector2 chestPos = _chestAnchor != null ? (Vector2)_chestAnchor.position : bossPos;
            TickOrb(dt, bossPos, chestPos);
        }

        public void TickOrb(float dt, Vector2 bossCenterPos, Vector2 chestWorldPos)
        {
            if (!_initialized || dt <= 0f)
            {
                return;
            }

            _lastBossCenterPos = bossCenterPos;
            _phaseAngleRad += _currentAngularSpeedRadPerSec * dt;

            if (!_isEasedIn)
            {
                _easeElapsed = Mathf.Min(_easeDurationSeconds, _easeElapsed + dt);
                float t = _easeDurationSeconds > 0f ? Mathf.Clamp01(_easeElapsed / _easeDurationSeconds) : 1f;
                _initPosRatio = t * t * (3f - 2f * t);
                if (_easeElapsed + 1e-5f >= _easeDurationSeconds)
                {
                    _easeElapsed = _easeDurationSeconds;
                    _initPosRatio = 1f;
                    _isEasedIn = true;
                }
            }

            if (_isSpiraling)
            {
                _spiralElapsed = Mathf.Min(_spiralDurationSeconds, _spiralElapsed + dt);
                if (_spiralElapsed + 1e-5f >= _spiralDurationSeconds)
                {
                    _spiralElapsed = _spiralDurationSeconds;
                    _currentRadius = 0f;
                }
                else
                {
                    float t = Mathf.Clamp01(_spiralElapsed / _spiralDurationSeconds);
                    float smoothT = t * t * (3f - 2f * t);
                    _currentRadius = Mathf.Lerp(_spiralStartRadius, 0f, smoothT);
                }
            }

            float spiralLerp = SpiralLerpRatio;
            Vector2 orbitCenter = Vector2.Lerp(bossCenterPos, chestWorldPos, spiralLerp);
            float curAng = _phaseAngleRad + _angleOffsetRad;
            Vector2 orbitPos = orbitCenter + new Vector2(Mathf.Cos(curAng), Mathf.Sin(curAng)) * _currentRadius;

            _position = _isEasedIn ? orbitPos : Vector2.Lerp(_spawnPos, orbitPos, _initPosRatio);
            SyncTransform();
            StepHaloPulse(dt);
        }

        public void PrepareForPoolReturn()
        {
            _initialized = false;
            _isSpiraling = false;
            _bossCenter = null;
            _chestAnchor = null;
            if (_trailRenderer != null)
            {
                _trailRenderer.Clear();
            }

            if (this != null && gameObject != null)
            {
                gameObject.SetActive(false);
            }
        }

        private void SetupCore(
            Vector2 spawnPos,
            Vector2 bossCenterPos,
            float angleOffsetRad,
            float orbitRadius,
            float normalAngularSpeed,
            float spiralAngularSpeed,
            float easeDurationSeconds)
        {
            if (gameObject != null && !gameObject.activeSelf)
            {
                gameObject.SetActive(true);
            }

            _lastBossCenterPos = bossCenterPos;
            _spawnPos = spawnPos;
            _position = spawnPos;
            _angleOffsetRad = angleOffsetRad;
            _phaseAngleRad = 0f;
            _orbitRadius = Mathf.Max(0.05f, orbitRadius);
            _currentRadius = _orbitRadius;
            _normalAngularSpeedRadPerSec = normalAngularSpeed;
            _spiralAngularSpeedRadPerSec = spiralAngularSpeed;
            _currentAngularSpeedRadPerSec = normalAngularSpeed;
            _easeDurationSeconds = Mathf.Max(0f, easeDurationSeconds);
            _easeElapsed = 0f;
            _isEasedIn = _easeDurationSeconds <= 0f;
            _initPosRatio = _isEasedIn ? 1f : 0f;
            _isSpiraling = false;
            _spiralElapsed = 0f;
            _spiralStartRadius = _orbitRadius;
            _haloPulseElapsed = 0f;
            _initialized = true;

            CacheHaloScale();
            SyncTransform();
            ApplyTrailTime(_normalTrailTimeSeconds);
            if (_trailRenderer != null)
            {
                _trailRenderer.Clear();
            }
        }

        private void CacheHaloScale()
        {
            if (!_hasHaloBaseScale && _orbHaloTransform != null)
            {
                Vector3 ls = _orbHaloTransform.localScale;
                _haloBaseScale = ls.sqrMagnitude > 1e-4f ? ls : Vector3.one;
                _hasHaloBaseScale = true;
            }
        }

        private void StepHaloPulse(float dt)
        {
            if (_orbHaloTransform == null || dt <= 0f)
            {
                return;
            }

            CacheHaloScale();
            _haloPulseElapsed += dt;
            float speed = _isSpiraling ? 8.0f : 4.2f;
            float wave = 0.5f + 0.5f * Mathf.Sin(_haloPulseElapsed * speed);
            float factor = Mathf.Lerp(0.90f, 1.12f, wave);
            _orbHaloTransform.localScale = _haloBaseScale * factor;
        }

        private void ApplyTrailTime(float timeSeconds)
        {
            if (_trailRenderer != null)
            {
                _trailRenderer.time = Mathf.Max(0.05f, timeSeconds);
            }
        }

        private static float ComputeSlotAngleRad(int slotIndex, int totalSlots)
        {
            int safeTotal = Mathf.Max(1, totalSlots);
            return (Mathf.PI * 2f * slotIndex) / safeTotal;
        }

        private void SyncTransform()
        {
            transform.position = new Vector3(_position.x, _position.y, transform.position.z);
        }
    }
}
