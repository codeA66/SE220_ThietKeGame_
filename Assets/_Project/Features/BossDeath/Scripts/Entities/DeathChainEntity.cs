using System;
using System.Collections.Generic;
using DeadCells.Combat;
using DeadCells.Player;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Segmented rotting chain sub-entity shared by SoulUltimate, ExitToAdele, and EnterDeathArena (DeathChain.hx).
    /// Distance-scaled speed: Clamp(dist / 7.5u, 0.7, 1.5) * 22.5 = 15.75..33.75 u/s.
    /// Pools RottingCorps0..4 segments along origin->tip with 2D lit material, subtle extending slack that pulls taut
    /// on grab, optional persistent fx_AdelechainGrab last-frame hold around the grabbed Hero, zero per-frame heap
    /// allocations, fires onTargetGrabbed strictly once within grabRadius (0.75u), and self-cleans if target dies/vanishes.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DeathChainEntity : MonoBehaviour
    {
        public const float DefaultGrabRadiusUnits = 0.75f;
        public const float DistanceScaleDivisorUnits = 7.5f;
        public const float MinSpeedFactor = 0.7f;
        public const float MaxSpeedFactor = 1.5f;
        public const float UnitsPerCellTick = 22.5f;
        public const float MinSpeedUnitsPerSec = MinSpeedFactor * UnitsPerCellTick;
        public const float MaxSpeedUnitsPerSec = MaxSpeedFactor * UnitsPerCellTick;
        public const float DefaultSegmentSpacingUnits = 0.625f; // 20 px @ 32 PPU
        public const string DefaultSortingLayerName = "Actors";
        public const int DefaultSortingOrder = -2;
        public const float DefaultMaxTurnRateDegPerSec = 95f;
        public const float DefaultHomingCutoffDistanceUnits = 2.25f;
        private const float MinTravelBeforePassCutoffUnits = 1.0f;
        private const int MaxPooledSegments = 64;
        private const float MaxGrabAuraAlpha = 0.16f;

        [Header("Visuals & Audio")]
        [SerializeField] private Sprite _linkSprite;
        [SerializeField] private Sprite[] _linkSprites = Array.Empty<Sprite>();
        [SerializeField] private Material _linkMaterial;
        [SerializeField] private Sprite _handSprite;
        [SerializeField] private SpriteRenderer _handRenderer;
        [SerializeField] private SpriteRenderer _grabHoldRenderer;
        [SerializeField] private Sprite _grabHoldLastFrameSprite;
        [SerializeField] private SpriteRenderer _grabAuraHalo;
        [SerializeField] private ParticleSystem _chainGrabSparks;
        [SerializeField] private AudioSource _sfxSource;
        [SerializeField] private AudioClip _loopSfx;
        [SerializeField] private AudioClip _grabSfx;
        [SerializeField, Min(0.2f)] private float _segmentSpacingUnits = DefaultSegmentSpacingUnits;
        [SerializeField] private string _sortingLayerName = DefaultSortingLayerName;
        [SerializeField] private int _sortingOrder = DefaultSortingOrder;
        [SerializeField] private string _grabHoldSortingLayerName = "VFX";
        [SerializeField] private int _grabHoldSortingOrder = 15;
        [SerializeField, Min(0f)] private float _extendSlackAmplitudeUnits = 0.35f;

        private readonly List<SpriteRenderer> _segmentPool = new List<SpriteRenderer>(MaxPooledSegments);

        private Transform _target;
        private Health _targetHealth;
        private PlayerController _targetPlayer;
        private Vector2 _originPosition;
        private Vector2 _tipPosition;
        private Vector2 _moveDirection = Vector2.right;
        private Vector2 _targetOffset;
        private float _speedUnitsPerSec = MinSpeedUnitsPerSec;
        private float _launchDelayRemaining;
        private float _grabRadiusUnits = DefaultGrabRadiusUnits;
        private Action<DeathChainEntity, Vector2> _onTargetGrabbed;
        private Action<DeathChainEntity> _poolRelease;
        private VfxSpawner _vfxSpawner;
        private VfxDefinition _grabVfx;

        private bool _initialized;
        private bool _isActive = true;
        private bool _hasGrabbed;
        private bool _isDisposed;
        private bool _grabHoldVisible;
        private bool _grabHoldPending;
        private PooledVfx _pendingGrabVfx;
        private uint _pendingGrabVfxToken;
        private Vector2 _pendingGrabPos;
        private int _pendingGrabFacing = 1;
        private Vector3 _grabAuraBaseScale = Vector3.one;
        private bool _hasGrabAuraBaseScale;
        private float _grabAuraPulseElapsed;
        private bool _homingLockedOut;
        private float _distanceTraveledSinceLaunch;

        public bool AutoTickInUnityLifecycle { get; set; } = true;
        public bool SelfCleanWhenTargetDead { get; set; } = true;
        public bool SuppressGrabEffects { get; set; }
        /// <summary>Downward sag kept after the grab, in units (0 = taut). Cleared when the chain is disposed.</summary>
        public float GrabbedSlackUnits { get; set; }
        public bool HonorTargetInvulnerability { get; set; } = true;
        public bool EnablePassThroughHomingCutoff { get; set; } = true;
        public bool PlayLoopSfx { get; set; } = true;
        public float MaxTurnRateDegPerSec { get; set; } = DefaultMaxTurnRateDegPerSec;
        public bool IsPooled => _poolRelease != null;
        public bool IsHomingLockedOut => _homingLockedOut;
        public Vector2 MoveDirection => _moveDirection;

        public Vector2 OriginPosition => _originPosition;
        public Vector2 TipPosition => _tipPosition;
        public float SpeedUnitsPerSec => _speedUnitsPerSec;
        public float GrabRadiusUnits => _grabRadiusUnits;
        public bool HasGrabbed => _hasGrabbed;
        public bool IsActive => _isActive && !_isDisposed;
        public bool IsDisposed => _isDisposed;
        public bool IsGrabHoldVisible => _grabHoldVisible && _grabHoldRenderer != null && _grabHoldRenderer.enabled;
        public bool IsGrabHoldPending => _grabHoldPending;
        public int GrabAuraPulseTickCount { get; private set; }
        public bool HandFlipY => _handRenderer != null && _handRenderer.flipY;
        public int ActiveSegmentCount { get; private set; }
        public float SegmentSpacingUnits => _segmentSpacingUnits;
        public string SortingLayerName => _sortingLayerName;
        public int SortingOrder => _sortingOrder;
        public Material LinkMaterial => _linkMaterial;
        public IReadOnlyList<Sprite> LinkSprites => _linkSprites ?? Array.Empty<Sprite>();
        public SpriteRenderer GrabHoldRenderer => _grabHoldRenderer;

        public static float ComputeScaledSpeedUnitsPerSec(float distanceUnits)
        {
            float factor = Mathf.Clamp(distanceUnits / DistanceScaleDivisorUnits, MinSpeedFactor, MaxSpeedFactor);
            return factor * UnitsPerCellTick;
        }

        public void SetPoolRelease(Action<DeathChainEntity> poolRelease)
        {
            _poolRelease = poolRelease;
        }

        public void SetSpeedOverride(float speedUnitsPerSec)
        {
            if (speedUnitsPerSec > 0.1f)
            {
                _speedUnitsPerSec = speedUnitsPerSec;
            }
        }

        public void SetSegmentSpacing(float spacingUnits)
        {
            _segmentSpacingUnits = Mathf.Max(0.2f, spacingUnits);
        }

        public void SetLaunchDelay(float delaySeconds)
        {
            _launchDelayRemaining = Mathf.Max(0f, delaySeconds);
        }

        public void ResetHomingLockout()
        {
            _homingLockedOut = false;
            _distanceTraveledSinceLaunch = 0f;
        }

        public void StopLoopSfx()
        {
            if (_sfxSource != null && _sfxSource.isPlaying)
            {
                _sfxSource.Stop();
            }
        }

        public void Initialize(
            Vector2 originPos,
            Transform target,
            float grabRadius,
            Action<DeathChainEntity, Vector2> onTargetGrabbed,
            Vector2 targetOffset = default,
            VfxSpawner vfxSpawner = null,
            VfxDefinition grabVfx = null,
            AudioClip grabSfx = null,
            AudioClip loopSfx = null)
        {
            if (gameObject != null && !gameObject.activeSelf)
            {
                gameObject.SetActive(true);
            }

            _originPosition = originPos;
            _tipPosition = originPos;
            _target = target;
            _targetHealth = target != null ? target.GetComponentInParent<Health>() : null;
            _targetPlayer = target != null ? target.GetComponentInParent<PlayerController>() : null;
            _targetOffset = targetOffset;
            _grabRadiusUnits = Mathf.Max(0.05f, grabRadius);
            _onTargetGrabbed = onTargetGrabbed;
            _vfxSpawner = vfxSpawner;
            _grabVfx = grabVfx;
            if (grabSfx != null)
            {
                _grabSfx = grabSfx;
            }

            if (loopSfx != null)
            {
                _loopSfx = loopSfx;
            }

            Vector2 initialTarget = GetTargetWorldPosition();
            Vector2 initialDelta = initialTarget - _originPosition;
            float initialDistance = initialDelta.magnitude;
            _moveDirection = initialDistance > 1e-6f ? (initialDelta / initialDistance) : Vector2.right;
            _speedUnitsPerSec = ComputeScaledSpeedUnitsPerSec(initialDistance);
            _launchDelayRemaining = 0f;

            _hasGrabbed = false;
            _isDisposed = false;
            _isActive = true;
            _initialized = true;
            _homingLockedOut = false;
            _distanceTraveledSinceLaunch = 0f;
            GrabAuraPulseTickCount = 0;

            transform.position = new Vector3(_originPosition.x, _originPosition.y, transform.position.z);
            EnsureVisuals();
            if (_handRenderer != null)
            {
                _handRenderer.enabled = true;
            }

            HideGrabHold();
            UpdateChainVisuals();

            StopLoopSfx();
            if (PlayLoopSfx && _sfxSource != null && _loopSfx != null && _sfxSource.isActiveAndEnabled)
            {
                _sfxSource.clip = _loopSfx;
                _sfxSource.loop = true;
                _sfxSource.Play();
            }
        }

        public void SetOriginPosition(Vector2 originPos)
        {
            _originPosition = originPos;
            transform.position = new Vector3(_originPosition.x, _originPosition.y, transform.position.z);
            UpdateChainVisuals();
        }

        /// <summary>
        /// Displays the persistent fx_AdelechainGrab last-frame overlay anchored around the grabbed Hero
        /// (DeathChain.hx:235-269) until HideGrabHold(), SetActive(false), or DisposeChain().
        /// </summary>
        public void ShowGrabHold(Vector2 worldPos, int facingDirection = 1)
        {
            if (_isDisposed)
            {
                return;
            }

            _grabHoldPending = false;
            if (_pendingGrabVfx != null)
            {
                _pendingGrabVfx.StopAndRelease(_pendingGrabVfxToken);
                _pendingGrabVfx = null;
            }

            _pendingGrabVfxToken = 0u;

            EnsureGrabHoldRenderer();
            if (_grabHoldRenderer == null)
            {
                return;
            }

            if (_grabHoldLastFrameSprite != null)
            {
                _grabHoldRenderer.sprite = _grabHoldLastFrameSprite;
            }

            if (_grabHoldRenderer.sprite == null)
            {
                return;
            }

            _grabHoldVisible = true;
            _grabAuraPulseElapsed = 0f;
            _grabHoldRenderer.transform.position = new Vector3(worldPos.x, worldPos.y, transform.position.z);
            _grabHoldRenderer.flipX = facingDirection < 0;
            _grabHoldRenderer.enabled = true;
            SetGrabAuraActive(true);
        }

        /// <summary>
        /// Defers showing the persistent grab-hold sprite until the initial ChainGrab VFX finishes playing
        /// so the two overlays never stack additively over the player silhouette.
        /// Falls back to immediate ShowGrabHold when waitForVfx is null or inactive.
        /// </summary>
        public void ShowGrabHoldAfterVfx(Vector2 worldPos, int facingDirection, PooledVfx waitForVfx)
        {
            if (_isDisposed)
            {
                return;
            }

            uint token = waitForVfx != null ? waitForVfx.PlaybackToken : 0u;
            if (waitForVfx == null || !waitForVfx.IsPlayingToken(token))
            {
                ShowGrabHold(worldPos, facingDirection);
                return;
            }

            _pendingGrabVfx = waitForVfx;
            _pendingGrabVfxToken = token;
            _pendingGrabPos = worldPos;
            _pendingGrabFacing = facingDirection;
            _grabHoldPending = true;
            _grabHoldVisible = false;

            if (_grabHoldRenderer != null)
            {
                _grabHoldRenderer.enabled = false;
            }

            SetGrabAuraActive(false);
        }

        public void HideGrabHold()
        {
            _grabHoldVisible = false;
            _grabHoldPending = false;
            if (_pendingGrabVfx != null)
            {
                _pendingGrabVfx.StopAndRelease(_pendingGrabVfxToken);
                _pendingGrabVfx = null;
            }

            _pendingGrabVfxToken = 0u;
            if (_grabHoldRenderer != null)
            {
                _grabHoldRenderer.enabled = false;
            }

            SetGrabAuraActive(false);
        }

        public void SetActive(bool active)
        {
            if (_isDisposed)
            {
                return;
            }

            _isActive = active;
            if (!active)
            {
                HideGrabHold();
            }

            if (gameObject != null)
            {
                gameObject.SetActive(active);
            }

            if (!active && _sfxSource != null && _sfxSource.isPlaying)
            {
                _sfxSource.Stop();
            }
        }

        public void DisposeChain()
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            _isActive = false;
            GrabbedSlackUnits = 0f;
            _initialized = false;
            _hasGrabbed = false;
            _onTargetGrabbed = null;
            _target = null;
            _targetHealth = null;
            _targetPlayer = null;
            HideGrabHold();
            StopLoopSfx();

            if (_poolRelease != null)
            {
                if (_handRenderer != null)
                {
                    _handRenderer.enabled = false;
                }

                for (int i = 0; i < _segmentPool.Count; i++)
                {
                    if (_segmentPool[i] != null)
                    {
                        _segmentPool[i].enabled = false;
                    }
                }

                ActiveSegmentCount = 0;
                if (this != null && gameObject != null)
                {
                    gameObject.SetActive(false);
                }

                _poolRelease(this);
                return;
            }

            if (this != null && gameObject != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(gameObject);
                }
                else
                {
                    DestroyImmediate(gameObject);
                }
            }
        }

        private void Update()
        {
            if (AutoTickInUnityLifecycle && _initialized && _isActive && !_isDisposed)
            {
                Tick(Time.deltaTime);
            }
            else if (_grabHoldPending)
            {
                if (_hasGrabbed && _target != null)
                {
                    _tipPosition = GetTargetWorldPosition();
                    TryCompletePendingGrabHold(_tipPosition);
                }
                else
                {
                    TryCompletePendingGrabHold(_pendingGrabPos);
                }
            }
            else if (_grabHoldVisible && !_hasGrabbed)
            {
                StepGrabAuraPulse(Time.deltaTime);
            }
        }

        public void Tick(float dt)
        {
            if (!_initialized || !_isActive || _isDisposed || dt <= 0f)
            {
                return;
            }

            if (_target == null || (SelfCleanWhenTargetDead && _targetHealth != null && !_targetHealth.IsAlive))
            {
                DisposeChain();
                return;
            }

            Vector2 targetWorld = GetTargetWorldPosition();

            if (_hasGrabbed)
            {
                _tipPosition = targetWorld;
                if (_grabHoldPending)
                {
                    TryCompletePendingGrabHold(_tipPosition);
                }

                UpdateChainVisuals();
                StepGrabAuraPulse(dt);
                return;
            }

            if (_launchDelayRemaining > 0f)
            {
                _launchDelayRemaining = Mathf.Max(0f, _launchDelayRemaining - dt);
                Vector2 aimDelta = targetWorld - _originPosition;
                if (aimDelta.sqrMagnitude > 1e-6f)
                {
                    _moveDirection = aimDelta.normalized;
                    _tipPosition = _originPosition + _moveDirection * 0.45f;
                }

                UpdateChainVisuals();
                return;
            }

            Vector2 toTarget = targetWorld - _tipPosition;
            float dist = toTarget.magnitude;
            float step = _speedUnitsPerSec * dt;
            bool evading = HonorTargetInvulnerability && IsTargetEvadingGrab();

            if (!_homingLockedOut && EnablePassThroughHomingCutoff && MaxTurnRateDegPerSec > 0f)
            {
                bool withinCutoff = dist <= DefaultHomingCutoffDistanceUnits;
                bool passedTarget = _distanceTraveledSinceLaunch >= MinTravelBeforePassCutoffUnits &&
                                    Vector2.Dot(toTarget, _moveDirection) < 0f;
                if (withinCutoff || passedTarget)
                {
                    _homingLockedOut = true;
                }
            }

            // Gently steer toward target with a bounded angular turn-rate until pass-through homing cutoff locks
            // the chain straight so agile players can evade cleanly without U-turns into their back.
            if (!evading && !_homingLockedOut && dist > 1e-4f)
            {
                Vector2 desiredDir = toTarget / dist;
                if (MaxTurnRateDegPerSec > 0f && _moveDirection.sqrMagnitude > 1e-6f)
                {
                    float curAngle = Mathf.Atan2(_moveDirection.y, _moveDirection.x) * Mathf.Rad2Deg;
                    float desiredAngle = Mathf.Atan2(desiredDir.y, desiredDir.x) * Mathf.Rad2Deg;
                    float maxDelta = MaxTurnRateDegPerSec * dt;
                    float nextAngle = Mathf.MoveTowardsAngle(curAngle, desiredAngle, maxDelta) * Mathf.Deg2Rad;
                    _moveDirection = new Vector2(Mathf.Cos(nextAngle), Mathf.Sin(nextAngle));
                }
                else
                {
                    _moveDirection = desiredDir;
                }
            }

            Vector2 prevTip = _tipPosition;
            Vector2 nextTip = prevTip + _moveDirection * step;

            if (!evading && DistancePointToSegment(targetWorld, prevTip, nextTip) <= _grabRadiusUnits)
            {
                _tipPosition = targetWorld;
                _hasGrabbed = true;
                UpdateChainVisuals();

                if (_sfxSource != null && _sfxSource.isActiveAndEnabled)
                {
                    if (_sfxSource.isPlaying)
                    {
                        _sfxSource.Stop();
                    }

                    if (!SuppressGrabEffects && _grabSfx != null)
                    {
                        _sfxSource.PlayOneShot(_grabSfx);
                    }
                }

                if (!SuppressGrabEffects)
                {
                    int facing = _target != null && _target.localScale.x < 0f ? -1 : 1;
                    PooledVfx grabVfxHandle = null;
                    if (_vfxSpawner != null && _grabVfx != null)
                    {
                        grabVfxHandle = _vfxSpawner.PlayHandle(_grabVfx, _tipPosition, flipX: facing < 0);
                        if (grabVfxHandle != null && _target != null)
                        {
                            grabVfxHandle.AttachTo(_target, new Vector3(_targetOffset.x, _targetOffset.y, 0f));
                        }
                    }

                    ShowGrabHoldAfterVfx(_tipPosition, facing, grabVfxHandle);
                }

                Action<DeathChainEntity, Vector2> callback = _onTargetGrabbed;
                _onTargetGrabbed = null;
                callback?.Invoke(this, _tipPosition);
                return;
            }

            _tipPosition = nextTip;
            _distanceTraveledSinceLaunch += step;
            UpdateChainVisuals();
        }

        private bool IsTargetEvadingGrab()
        {
            if (_targetPlayer != null)
            {
                if (_targetPlayer.IsPostCutsceneGraceActive)
                {
                    return true;
                }

                if (_targetPlayer.Context != null && _targetPlayer.Context.IsInvulnerable)
                {
                    return true;
                }
            }

            if (_targetHealth != null && _targetHealth.IsInvulnerable)
            {
                return true;
            }

            return false;
        }

        private static float DistancePointToSegment(Vector2 point, Vector2 segStart, Vector2 segEnd)
        {
            Vector2 ab = segEnd - segStart;
            float sqrLen = ab.sqrMagnitude;
            if (sqrLen <= 1e-8f)
            {
                return Vector2.Distance(point, segStart);
            }

            float t = Mathf.Clamp01(Vector2.Dot(point - segStart, ab) / sqrLen);
            Vector2 closest = segStart + ab * t;
            return Vector2.Distance(point, closest);
        }

        private Vector2 GetTargetWorldPosition()
        {
            return _target != null ? (Vector2)_target.position + _targetOffset : _tipPosition;
        }

        private void EnsureVisuals()
        {
            if (_handRenderer == null && _handSprite != null)
            {
                var handGo = new GameObject("RottingHand");
                handGo.transform.SetParent(transform, false);
                _handRenderer = handGo.AddComponent<SpriteRenderer>();
                _handRenderer.sprite = _handSprite;
            }

            if (_handRenderer != null)
            {
                if (_linkMaterial != null)
                {
                    _handRenderer.sharedMaterial = _linkMaterial;
                }

                _handRenderer.sortingLayerName = _sortingLayerName;
                _handRenderer.sortingOrder = _sortingOrder + 1;
            }

            EnsureGrabHoldRenderer();

            if (_linkMaterial != null)
            {
                for (int i = 0; i < _segmentPool.Count; i++)
                {
                    if (_segmentPool[i] != null)
                    {
                        _segmentPool[i].sharedMaterial = _linkMaterial;
                    }
                }
            }
        }

        private void EnsureSegmentCapacity(int requiredCount)
        {
            if (requiredCount <= _segmentPool.Count || !HasAnyLinkSprite())
            {
                return;
            }

            int cappedTarget = Mathf.Min(MaxPooledSegments, requiredCount);
            for (int i = _segmentPool.Count; i < cappedTarget; i++)
            {
                var segGo = new GameObject($"Link_{i}");
                segGo.transform.SetParent(transform, false);
                var sr = segGo.AddComponent<SpriteRenderer>();
                sr.sprite = ResolveLinkSprite(i);
                if (_linkMaterial != null)
                {
                    sr.sharedMaterial = _linkMaterial;
                }

                sr.sortingLayerName = _sortingLayerName;
                sr.sortingOrder = _sortingOrder;
                sr.enabled = false;
                _segmentPool.Add(sr);
            }
        }

        private void EnsureGrabHoldRenderer()
        {
            if (_grabHoldRenderer == null && _grabHoldLastFrameSprite != null)
            {
                var holdGo = new GameObject("ChainGrabHold");
                holdGo.transform.SetParent(transform, false);
                _grabHoldRenderer = holdGo.AddComponent<SpriteRenderer>();
                _grabHoldRenderer.sprite = _grabHoldLastFrameSprite;
                _grabHoldRenderer.sortingLayerName = _grabHoldSortingLayerName;
                _grabHoldRenderer.sortingOrder = _grabHoldSortingOrder;
                _grabHoldRenderer.enabled = false;
            }

            if (_grabAuraHalo != null && !_hasGrabAuraBaseScale)
            {
                Vector3 ls = _grabAuraHalo.transform.localScale;
                _grabAuraBaseScale = ls.sqrMagnitude > 1e-4f ? ls : Vector3.one;
                _hasGrabAuraBaseScale = true;
            }
        }

        private void SetGrabAuraActive(bool active)
        {
            if (_grabAuraHalo != null)
            {
                if (!_hasGrabAuraBaseScale)
                {
                    Vector3 ls = _grabAuraHalo.transform.localScale;
                    _grabAuraBaseScale = ls.sqrMagnitude > 1e-4f ? ls : Vector3.one;
                    _hasGrabAuraBaseScale = true;
                }

                _grabAuraHalo.enabled = active;
                if (active)
                {
                    Color c = _grabAuraHalo.color;
                    c.a = Mathf.Min(c.a, MaxGrabAuraAlpha);
                    _grabAuraHalo.color = c;
                }
                else
                {
                    _grabAuraHalo.transform.localScale = _grabAuraBaseScale;
                }
            }

            if (_chainGrabSparks != null)
            {
                if (active)
                {
                    if (Application.isPlaying && !_chainGrabSparks.isPlaying)
                    {
                        _chainGrabSparks.Play(true);
                    }
                }
                else
                {
                    _chainGrabSparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
        }

        private void TryCompletePendingGrabHold(Vector2 worldPos)
        {
            if (!_grabHoldPending)
            {
                return;
            }

            if (_pendingGrabVfx == null || !_pendingGrabVfx.IsPlayingToken(_pendingGrabVfxToken))
            {
                _grabHoldPending = false;
                _pendingGrabVfx = null;
                _pendingGrabVfxToken = 0u;
                ShowGrabHold(worldPos, _pendingGrabFacing);
            }
        }

        private void StepGrabAuraPulse(float dt)
        {
            if (!_grabHoldVisible || _grabAuraHalo == null || dt <= 0f)
            {
                return;
            }

            GrabAuraPulseTickCount++;
            _grabAuraPulseElapsed += dt;
            float wave = 0.5f + 0.5f * Mathf.Sin(_grabAuraPulseElapsed * 5.2f);
            float factor = Mathf.Lerp(0.92f, 1.08f, wave);
            _grabAuraHalo.transform.localScale = _grabAuraBaseScale * factor;

            Color c = _grabAuraHalo.color;
            c.a = Mathf.Lerp(0.08f, MaxGrabAuraAlpha, wave);
            _grabAuraHalo.color = c;
        }

        private bool HasAnyLinkSprite()
        {
            if (_linkSprites != null)
            {
                for (int i = 0; i < _linkSprites.Length; i++)
                {
                    if (_linkSprites[i] != null)
                    {
                        return true;
                    }
                }
            }

            return _linkSprite != null;
        }

        private Sprite ResolveLinkSprite(int segmentIndex)
        {
            if (_linkSprites != null && _linkSprites.Length > 0)
            {
                int count = _linkSprites.Length;
                int start = segmentIndex % count;
                for (int offset = 0; offset < count; offset++)
                {
                    Sprite candidate = _linkSprites[(start + offset) % count];
                    if (candidate != null)
                    {
                        return candidate;
                    }
                }
            }

            return _linkSprite;
        }

        private void UpdateChainVisuals()
        {
            Vector2 delta = _tipPosition - _originPosition;
            float length = delta.magnitude;
            float angleDeg = length > 1e-4f ? Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg : 0f;

            if (_handRenderer != null)
            {
                _handRenderer.transform.position = new Vector3(_tipPosition.x, _tipPosition.y, transform.position.z);
                _handRenderer.transform.rotation = Quaternion.Euler(0f, 0f, angleDeg);
                _handRenderer.flipY = Mathf.Abs(angleDeg) > 90f;
            }

            if (_grabHoldVisible && _grabHoldRenderer != null)
            {
                _grabHoldRenderer.transform.position = new Vector3(_tipPosition.x, _tipPosition.y, transform.position.z);
            }

            if (!HasAnyLinkSprite())
            {
                ActiveSegmentCount = 0;
                return;
            }

            float spacing = Mathf.Max(0.2f, _segmentSpacingUnits);
            int needed = Mathf.Min(MaxPooledSegments, Mathf.FloorToInt(length / spacing));
            EnsureSegmentCapacity(needed);
            needed = Mathf.Min(_segmentPool.Count, needed);
            ActiveSegmentCount = needed;
            Vector2 dir = length > 1e-4f ? delta / length : Vector2.right;

            // Subtle organic downward catenary slack while extending; pulls taut straight once grabbed.
            float slackMagnitude = 0f;
            Vector2 sagNormal = Vector2.zero;
            float slackAmplitude = _hasGrabbed ? GrabbedSlackUnits : _extendSlackAmplitudeUnits;
            if (slackAmplitude > 0f && length > spacing)
            {
                float horizontalFactor = Mathf.Clamp01(Mathf.Abs(dir.x) * 1.25f);
                slackMagnitude = _hasGrabbed
                    ? Mathf.Min(slackAmplitude, length * 0.12f) * Mathf.Lerp(0.35f, 1f, horizontalFactor)
                    : Mathf.Min(slackAmplitude, length * 0.06f) * horizontalFactor;
                sagNormal = new Vector2(-dir.y, dir.x);
                if (sagNormal.y > 0f)
                {
                    sagNormal = -sagNormal;
                }
            }

            Quaternion straightRot = Quaternion.Euler(0f, 0f, angleDeg);

            for (int i = 0; i < _segmentPool.Count; i++)
            {
                SpriteRenderer sr = _segmentPool[i];
                if (sr == null)
                {
                    continue;
                }

                if (i < needed)
                {
                    float distAlong = (i + 0.5f) * spacing;
                    Vector2 pos = _originPosition + dir * distAlong;
                    float segAngleDeg = angleDeg;
                    Quaternion segRot = straightRot;

                    if (slackMagnitude > 1e-4f && needed > 1)
                    {
                        float t = (i + 0.5f) / needed;
                        float sinPiT = Mathf.Sin(t * Mathf.PI);
                        pos += sagNormal * (slackMagnitude * sinPiT);

                        float dSagDt = slackMagnitude * Mathf.PI * Mathf.Cos(t * Mathf.PI);
                        Vector2 tangent = dir * length + sagNormal * dSagDt;
                        if (tangent.sqrMagnitude > 1e-6f)
                        {
                            segAngleDeg = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg;
                            segRot = Quaternion.Euler(0f, 0f, segAngleDeg);
                        }
                    }

                    sr.transform.position = new Vector3(pos.x, pos.y, transform.position.z);
                    sr.transform.rotation = segRot;
                    sr.flipY = Mathf.Abs(segAngleDeg) > 90f;
                    sr.enabled = true;
                }
                else
                {
                    sr.enabled = false;
                }
            }
        }
    }
}
