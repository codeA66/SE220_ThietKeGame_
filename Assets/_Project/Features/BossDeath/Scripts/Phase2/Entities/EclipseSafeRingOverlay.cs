using System;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Prewarmed 64-segment circular telegraph/safe-pocket overlay used by Stage 2B
    /// Voltaic Lance skid-halt rings (P2_05) and Eclipse Judgement Beat 3 center collapse (P2_ULT).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EclipseSafeRingOverlay : MonoBehaviour, IPooledBossSubEntity
    {
        public const int RingSegmentCount = 64;
        public const int RingVertexCount = RingSegmentCount + 1;

        [SerializeField] private LineRenderer _lineRenderer;
        [SerializeField] private SpriteRenderer _dangerFillRenderer;

        private readonly Vector3[] _ringPoints = new Vector3[RingVertexCount];

        private Action<EclipseSafeRingOverlay> _poolRelease;
        private Vector2 _center;
        private float _radiusUnits = 2.6f;
        private float _durationSeconds = 0.40f;
        private float _elapsed;
        private bool _isActiveInPool;
        private bool _isReturning;

        public bool AutoTickInUnityLifecycle { get; set; }
        public bool IsActiveInPool => _isActiveInPool;
        public Vector2 Center => _center;
        public float RadiusUnits => _radiusUnits;
        public LineRenderer LineRenderer => _lineRenderer;
        public int VertexCapacity => _ringPoints.Length;

        private void Awake()
        {
            EnsureComponents();
        }

        private void OnDisable()
        {
            if (_isActiveInPool && !_isReturning)
            {
                ReturnToPool();
            }
        }

        private void Update()
        {
            if (AutoTickInUnityLifecycle && _isActiveInPool)
            {
                Tick(Time.deltaTime);
            }
        }

        public void SetPoolRelease(Action<EclipseSafeRingOverlay> poolRelease)
        {
            _poolRelease = poolRelease;
        }

        public void Activate(
            Vector2 center,
            float radiusUnits,
            float durationSeconds,
            Color ringColor,
            bool showDangerFill = false)
        {
            EnsureComponents();

            _isReturning = false;
            _center = center;
            _radiusUnits = Mathf.Max(0.15f, radiusUnits);
            _durationSeconds = Mathf.Max(0.02f, durationSeconds);
            _elapsed = 0f;

            Vector3 worldCenter = new Vector3(center.x, center.y, transform.position.z);
            transform.position = worldCenter;

            RebuildRingPoints(worldCenter, _radiusUnits);

            if (_lineRenderer != null)
            {
                _lineRenderer.useWorldSpace = true;
                _lineRenderer.positionCount = RingVertexCount;
                _lineRenderer.SetPositions(_ringPoints);
                _lineRenderer.startColor = ringColor;
                _lineRenderer.endColor = ringColor;
                _lineRenderer.enabled = true;
            }

            if (_dangerFillRenderer != null)
            {
                _dangerFillRenderer.enabled = showDangerFill;
                _dangerFillRenderer.transform.localScale = new Vector3(_radiusUnits * 2f, _radiusUnits * 2f, 1f);
            }

            _isActiveInPool = true;
            if (!gameObject.activeSelf)
            {
                gameObject.SetActive(true);
            }
        }

        public void CopyRingPoints(Vector3[] destination)
        {
            if (destination == null)
            {
                return;
            }

            int len = Mathf.Min(destination.Length, _ringPoints.Length);
            for (int i = 0; i < len; i++)
            {
                destination[i] = _ringPoints[i];
            }
        }

        public void Tick(float dt)
        {
            if (!_isActiveInPool || _isReturning || dt <= 0f)
            {
                return;
            }

            _elapsed += dt;
            if (_elapsed >= _durationSeconds)
            {
                ReturnToPool();
            }
        }

        public void ReturnToPool()
        {
            if (_isReturning)
            {
                return;
            }

            bool wasActive = _isActiveInPool;
            _isReturning = true;
            _isActiveInPool = false;

            if (_lineRenderer != null)
            {
                _lineRenderer.enabled = false;
            }

            if (_dangerFillRenderer != null)
            {
                _dangerFillRenderer.enabled = false;
            }

            if (this != null && gameObject != null && gameObject.activeSelf)
            {
                gameObject.SetActive(false);
            }

            if (wasActive)
            {
                _poolRelease?.Invoke(this);
            }

            _isReturning = false;
        }

        private void RebuildRingPoints(Vector3 worldCenter, float radius)
        {
            float step = (Mathf.PI * 2f) / RingSegmentCount;
            for (int i = 0; i < RingVertexCount; i++)
            {
                float angle = i * step;
                _ringPoints[i] = new Vector3(
                    worldCenter.x + Mathf.Cos(angle) * radius,
                    worldCenter.y + Mathf.Sin(angle) * radius,
                    worldCenter.z);
            }
        }

        private void EnsureComponents()
        {
            if (_lineRenderer == null)
            {
                _lineRenderer = GetComponent<LineRenderer>();
                if (_lineRenderer == null)
                {
                    _lineRenderer = gameObject.AddComponent<LineRenderer>();
                }
            }
        }
    }
}
