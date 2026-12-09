using System;
using System.Collections.Generic;
using DeadCells.Combat;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Segmented rotting chain sub-entity shared by SoulUltimate, ExitToAdele, and EnterDeathArena (DeathChain.hx).
    /// Distance-scaled speed: Clamp(dist / 7.5u, 0.7, 1.5) * 22.5 = 15.75..33.75 u/s.
    /// Pools RottingCorps segments along origin->tip with zero per-frame heap allocations,
    /// fires onTargetGrabbed strictly once within grabRadius (0.75u), and self-cleans if target dies/vanishes.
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
        private const float DefaultSegmentSpacingUnits = 0.75f;
        private const int MaxPooledSegments = 48;

        [Header("Visuals & Audio")]
        [SerializeField] private Sprite _linkSprite;
        [SerializeField] private Sprite _handSprite;
        [SerializeField] private SpriteRenderer _handRenderer;
        [SerializeField] private AudioSource _sfxSource;
        [SerializeField] private AudioClip _loopSfx;
        [SerializeField] private AudioClip _grabSfx;
        [SerializeField] private float _segmentSpacingUnits = DefaultSegmentSpacingUnits;
        [SerializeField] private string _sortingLayerName = "VFX";
        [SerializeField] private int _sortingOrder = 120;

        private readonly List<SpriteRenderer> _segmentPool = new List<SpriteRenderer>(MaxPooledSegments);

        private Transform _target;
        private Health _targetHealth;
        private Vector2 _originPosition;
        private Vector2 _tipPosition;
        private Vector2 _targetOffset;
        private float _speedUnitsPerSec = MinSpeedUnitsPerSec;
        private float _grabRadiusUnits = DefaultGrabRadiusUnits;
        private Action<DeathChainEntity, Vector2> _onTargetGrabbed;
        private VfxSpawner _vfxSpawner;
        private VfxDefinition _grabVfx;

        private bool _initialized;
        private bool _isActive = true;
        private bool _hasGrabbed;
        private bool _isDisposed;

        public bool AutoTickInUnityLifecycle { get; set; } = true;
        public bool SelfCleanWhenTargetDead { get; set; } = true;
        public bool SuppressGrabEffects { get; set; }

        public Vector2 OriginPosition => _originPosition;
        public Vector2 TipPosition => _tipPosition;
        public float SpeedUnitsPerSec => _speedUnitsPerSec;
        public float GrabRadiusUnits => _grabRadiusUnits;
        public bool HasGrabbed => _hasGrabbed;
        public bool IsActive => _isActive && !_isDisposed;
        public bool IsDisposed => _isDisposed;
        public int ActiveSegmentCount { get; private set; }

        public static float ComputeScaledSpeedUnitsPerSec(float distanceUnits)
        {
            float factor = Mathf.Clamp(distanceUnits / DistanceScaleDivisorUnits, MinSpeedFactor, MaxSpeedFactor);
            return factor * UnitsPerCellTick;
        }

        public void Initialize(
            Vector2 originPos,
            Transform target,
            float grabRadius,
            Action<DeathChainEntity, Vector2> onTargetGrabbed,
            Vector2 targetOffset = default,
            VfxSpawner vfxSpawner = null,
            VfxDefinition grabVfx = null,
            AudioClip grabSfx = null)
        {
            _originPosition = originPos;
            _tipPosition = originPos;
            _target = target;
            _targetHealth = target != null ? target.GetComponentInParent<Health>() : null;
            _targetOffset = targetOffset;
            _grabRadiusUnits = Mathf.Max(0.05f, grabRadius);
            _onTargetGrabbed = onTargetGrabbed;
            _vfxSpawner = vfxSpawner;
            _grabVfx = grabVfx;
            if (grabSfx != null)
            {
                _grabSfx = grabSfx;
            }

            Vector2 initialTarget = GetTargetWorldPosition();
            float initialDistance = Vector2.Distance(_originPosition, initialTarget);
            _speedUnitsPerSec = ComputeScaledSpeedUnitsPerSec(initialDistance);

            _hasGrabbed = false;
            _isDisposed = false;
            _isActive = true;
            _initialized = true;

            transform.position = new Vector3(_originPosition.x, _originPosition.y, transform.position.z);
            EnsureVisuals();
            UpdateChainVisuals();

            if (_sfxSource != null && _loopSfx != null && _sfxSource.isActiveAndEnabled)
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

        public void SetActive(bool active)
        {
            if (_isDisposed)
            {
                return;
            }

            _isActive = active;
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
            _onTargetGrabbed = null;

            if (_sfxSource != null && _sfxSource.isPlaying)
            {
                _sfxSource.Stop();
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
                UpdateChainVisuals();
                return;
            }

            Vector2 toTarget = targetWorld - _tipPosition;
            float dist = toTarget.magnitude;
            float step = _speedUnitsPerSec * dt;

            if (dist <= _grabRadiusUnits || dist - step <= _grabRadiusUnits)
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

                if (!SuppressGrabEffects && _vfxSpawner != null && _grabVfx != null)
                {
                    _vfxSpawner.Play(_grabVfx, new Vector3(_tipPosition.x, _tipPosition.y, transform.position.z));
                }

                Action<DeathChainEntity, Vector2> callback = _onTargetGrabbed;
                _onTargetGrabbed = null;
                callback?.Invoke(this, _tipPosition);
                return;
            }

            _tipPosition += (toTarget / dist) * step;
            UpdateChainVisuals();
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
                _handRenderer.sortingLayerName = _sortingLayerName;
                _handRenderer.sortingOrder = _sortingOrder + 1;
            }

            if (_linkSprite != null && _segmentPool.Count == 0)
            {
                for (int i = 0; i < MaxPooledSegments; i++)
                {
                    var segGo = new GameObject($"Link_{i}");
                    segGo.transform.SetParent(transform, false);
                    var sr = segGo.AddComponent<SpriteRenderer>();
                    sr.sprite = _linkSprite;
                    sr.sortingLayerName = _sortingLayerName;
                    sr.sortingOrder = _sortingOrder;
                    sr.enabled = false;
                    _segmentPool.Add(sr);
                }
            }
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
            }

            if (_segmentPool.Count == 0)
            {
                ActiveSegmentCount = 0;
                return;
            }

            float spacing = Mathf.Max(0.2f, _segmentSpacingUnits);
            int needed = Mathf.Min(_segmentPool.Count, Mathf.FloorToInt(length / spacing));
            ActiveSegmentCount = needed;
            Vector2 dir = length > 1e-4f ? delta / length : Vector2.right;
            Quaternion rot = Quaternion.Euler(0f, 0f, angleDeg);

            for (int i = 0; i < _segmentPool.Count; i++)
            {
                SpriteRenderer sr = _segmentPool[i];
                if (sr == null)
                {
                    continue;
                }

                if (i < needed)
                {
                    Vector2 pos = _originPosition + dir * ((i + 0.5f) * spacing);
                    sr.transform.position = new Vector3(pos.x, pos.y, transform.position.z);
                    sr.transform.rotation = rot;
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
