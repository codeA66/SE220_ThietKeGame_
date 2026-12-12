using System;
using System.Collections.Generic;
using DeadCells.Combat;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Prewarmed vertical lightning pillar used by Fulminant Spire Lattice (P2_02),
    /// Stage 2B Guillotine Dive sky-bolts (P2_01), and Eclipse Judgement Beats 1-2 (P2_ULT).
    /// Uses a preallocated Vector3[16] bolt point buffer and honors all Player i-frames.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SkyLightningPillarEntity : MonoBehaviour, IPooledBossSubEntity
    {
        public const int BoltSegmentCount = 16;
        public const float DefaultWidthUnits = 2.2f;
        public const float DefaultHeightUnits = 15.0f;
        public const float DefaultActiveSeconds = 0.22f;

        [SerializeField] private LineRenderer _telegraphRenderer;
        [SerializeField] private LineRenderer _boltLineRenderer;
        [SerializeField] private BoxCollider2D _strikeCollider;
        [SerializeField] private Light2D _pillarLight;

        private readonly Vector3[] _boltPoints = new Vector3[BoltSegmentCount];
        private readonly Collider2D[] _hitScratch = new Collider2D[8];
        private readonly HashSet<Health> _hitDedup = new HashSet<Health>(8);

        private Action<SkyLightningPillarEntity> _poolRelease;
        private Action<Health, DamageInfo> _onHitTarget;
        private Action<SkyLightningPillarEntity> _onStrikeBegan;
        private IGameRandom _rng;
        private LayerMask _targetMask;
        private ContactFilter2D _contactFilter;

        private Vector2 _groundBasePosition;
        private float _widthUnits = DefaultWidthUnits;
        private float _heightUnits = DefaultHeightUnits;
        private float _telegraphRemaining;
        private float _activeRemaining;
        private int _damage = 26;
        private bool _isActiveInPool;
        private bool _isTelegraphing;
        private bool _isStriking;
        private bool _isReturning;

        public bool AutoTickInUnityLifecycle { get; set; }
        public bool IsActiveInPool => _isActiveInPool;
        public bool IsTelegraphing => _isTelegraphing;
        public bool IsStriking => _isStriking;
        public float WidthUnits => _widthUnits;
        public float HeightUnits => _heightUnits;
        public BoxCollider2D StrikeCollider => _strikeCollider;
        public Light2D PillarLight => _pillarLight;
        public int BoltPointCapacity => _boltPoints.Length;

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

        public void SetPoolRelease(Action<SkyLightningPillarEntity> poolRelease)
        {
            _poolRelease = poolRelease;
        }

        public void Activate(
            Vector2 groundBasePosition,
            float widthUnits,
            float heightUnits,
            float telegraphSeconds,
            float activeSeconds,
            int damage,
            LayerMask targetMask,
            IGameRandom rng = null,
            Action<Health, DamageInfo> onHitTarget = null,
            Action<SkyLightningPillarEntity> onStrikeBegan = null)
        {
            EnsureComponents();

            _isReturning = false;
            _groundBasePosition = groundBasePosition;
            _widthUnits = Mathf.Max(0.25f, widthUnits);
            _heightUnits = Mathf.Max(1f, heightUnits);
            _telegraphRemaining = Mathf.Max(0.01f, telegraphSeconds);
            _activeRemaining = Mathf.Max(0.02f, activeSeconds);
            _damage = Mathf.Max(1, damage);
            _rng = rng;
            _onHitTarget = onHitTarget;
            _onStrikeBegan = onStrikeBegan;
            _hitDedup.Clear();

            _targetMask = targetMask.value != 0 ? targetMask : (1 << 7);
            _contactFilter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = _targetMask,
                useTriggers = true
            };

            Vector3 center = new Vector3(groundBasePosition.x, groundBasePosition.y + _heightUnits * 0.5f, transform.position.z);
            transform.position = center;

            if (_strikeCollider != null)
            {
                _strikeCollider.size = new Vector2(_widthUnits, _heightUnits);
                _strikeCollider.offset = Vector2.zero;
                _strikeCollider.isTrigger = true;
                _strikeCollider.enabled = false;
            }

            if (_telegraphRenderer != null)
            {
                _telegraphRenderer.useWorldSpace = true;
                _telegraphRenderer.positionCount = 2;
                _telegraphRenderer.startWidth = 0.14f;
                _telegraphRenderer.endWidth = 0.08f;
                _telegraphRenderer.startColor = new Color(1.0f, 0.72f, 0.25f, 0.78f);
                _telegraphRenderer.endColor = new Color(0.92f, 0.20f, 0.22f, 0.45f);
                _telegraphRenderer.SetPosition(0, new Vector3(groundBasePosition.x, groundBasePosition.y + _heightUnits, center.z));
                _telegraphRenderer.SetPosition(1, new Vector3(groundBasePosition.x, groundBasePosition.y, center.z));
                _telegraphRenderer.enabled = true;
            }

            if (_boltLineRenderer != null)
            {
                _boltLineRenderer.useWorldSpace = true;
                _boltLineRenderer.enabled = false;
            }

            if (_pillarLight != null)
            {
                _pillarLight.intensity = 0.35f;
                _pillarLight.enabled = true;
            }

            _isTelegraphing = true;
            _isStriking = false;
            _isActiveInPool = true;

            if (!gameObject.activeSelf)
            {
                gameObject.SetActive(true);
            }
        }

        public void CopyLastBoltPoints(Vector3[] destination)
        {
            if (destination == null)
            {
                return;
            }

            int len = Mathf.Min(destination.Length, _boltPoints.Length);
            for (int i = 0; i < len; i++)
            {
                destination[i] = _boltPoints[i];
            }
        }

        public void Tick(float dt)
        {
            if (!_isActiveInPool || _isReturning || dt <= 0f)
            {
                return;
            }

            if (_isTelegraphing)
            {
                _telegraphRemaining -= dt;
                if (_telegraphRenderer != null)
                {
                    float pulse = 0.55f + 0.45f * Mathf.Sin(Mathf.Max(0f, _telegraphRemaining) * 24f);
                    _telegraphRenderer.startColor = new Color(1.0f, 0.78f, 0.28f, 0.55f + 0.35f * pulse);
                    _telegraphRenderer.endColor = new Color(0.92f, 0.20f, 0.22f, 0.35f + 0.35f * pulse);
                }

                if (_telegraphRemaining <= 0f)
                {
                    BeginStrike();
                }

                return;
            }

            if (_isStriking)
            {
                EvaluateStrikeOverlap();
                _activeRemaining -= dt;
                if (_activeRemaining <= 0f)
                {
                    ReturnToPool();
                }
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
            _isTelegraphing = false;
            _isStriking = false;
            _onHitTarget = null;
            _onStrikeBegan = null;
            _hitDedup.Clear();

            if (_strikeCollider != null)
            {
                _strikeCollider.enabled = false;
            }

            if (_pillarLight != null)
            {
                _pillarLight.enabled = false;
            }

            if (_telegraphRenderer != null)
            {
                _telegraphRenderer.enabled = false;
            }

            if (_boltLineRenderer != null)
            {
                _boltLineRenderer.enabled = false;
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

        private void BeginStrike()
        {
            _isTelegraphing = false;
            _isStriking = true;

            BuildJaggedBoltPoints();

            if (_telegraphRenderer != null)
            {
                _telegraphRenderer.enabled = false;
            }

            if (_boltLineRenderer != null)
            {
                _boltLineRenderer.positionCount = BoltSegmentCount;
                _boltLineRenderer.SetPositions(_boltPoints);
                _boltLineRenderer.enabled = true;
            }

            if (_strikeCollider != null)
            {
                _strikeCollider.enabled = true;
            }

            if (_pillarLight != null)
            {
                _pillarLight.intensity = 1.1f;
                _pillarLight.enabled = true;
            }

            _onStrikeBegan?.Invoke(this);
            EvaluateStrikeOverlap();
        }

        private void BuildJaggedBoltPoints()
        {
            float baseX = _groundBasePosition.x;
            float baseY = _groundBasePosition.y;
            float z = transform.position.z;
            float maxJitter = _widthUnits * 0.35f;

            for (int i = 0; i < BoltSegmentCount; i++)
            {
                float t = (float)i / (BoltSegmentCount - 1);
                float y = baseY + _heightUnits * (1f - t);
                float jitter = 0f;
                if (i > 0 && i < BoltSegmentCount - 1)
                {
                    float sample = _rng != null ? _rng.Range(-1f, 1f) : Mathf.Sin((i + 1) * 2.13f);
                    jitter = sample * maxJitter;
                }

                _boltPoints[i] = new Vector3(baseX + jitter, y, z);
            }
        }

        private void EvaluateStrikeOverlap()
        {
            Vector2 center = new Vector2(_groundBasePosition.x, _groundBasePosition.y + _heightUnits * 0.5f);
            Vector2 size = new Vector2(_widthUnits, _heightUnits);
            int hitCount = Physics2D.OverlapBox(center, size, 0f, _contactFilter, _hitScratch);

            for (int i = 0; i < hitCount; i++)
            {
                Collider2D col = _hitScratch[i];
                _hitScratch[i] = null;
                if (col == null)
                {
                    continue;
                }

                Health targetHealth = col.TryGetComponent<Hurtbox>(out var hurtbox) && hurtbox.Target is Health h
                    ? h
                    : col.GetComponentInParent<Health>();

                if (targetHealth == null || !targetHealth.IsAlive || !_hitDedup.Add(targetHealth))
                {
                    continue;
                }

                int dir = col.transform.position.x >= _groundBasePosition.x ? 1 : -1;
                var info = new DamageInfo(
                    amount: _damage,
                    direction: dir,
                    knockback: 0f,
                    stun: 0f,
                    isCritical: false,
                    source: gameObject,
                    isProjectile: false,
                    isStomp: false,
                    bypassDamageFilter: false,
                    bypassInvulnerability: false);

                if (targetHealth.TakeDamage(in info))
                {
                    _onHitTarget?.Invoke(targetHealth, info);
                }
            }
        }

        private void EnsureComponents()
        {
            if (_strikeCollider == null)
            {
                _strikeCollider = GetComponent<BoxCollider2D>();
                if (_strikeCollider == null)
                {
                    _strikeCollider = gameObject.AddComponent<BoxCollider2D>();
                }
            }

            _strikeCollider.isTrigger = true;

            if (_boltLineRenderer == null)
            {
                _boltLineRenderer = GetComponent<LineRenderer>();
                if (_boltLineRenderer == null)
                {
                    _boltLineRenderer = gameObject.AddComponent<LineRenderer>();
                }
            }

            if (_telegraphRenderer == null)
            {
                foreach (LineRenderer lr in GetComponentsInChildren<LineRenderer>(true))
                {
                    if (lr != _boltLineRenderer)
                    {
                        _telegraphRenderer = lr;
                        break;
                    }
                }
            }

            if (_pillarLight == null)
            {
                _pillarLight = GetComponent<Light2D>();
                if (_pillarLight == null)
                {
                    _pillarLight = GetComponentInChildren<Light2D>(true);
                }
            }
        }
    }
}
