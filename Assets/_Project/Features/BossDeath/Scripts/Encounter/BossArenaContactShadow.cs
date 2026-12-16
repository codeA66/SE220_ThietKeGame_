using DeadCells.Core;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Zero-allocation grounded 2D contact shadow for Player and Boss Death in DeathArena.
    /// Anchors cleanly to FloorY (or one-way wooden platform topY=3.75u when above a platform span),
    /// scales and fades dynamically with jump/hover height, and optionally pulses a faint spectral
    /// floor rim beneath Boss Death when escalation stages intensify.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BossArenaContactShadow : MonoBehaviour
    {
        public const float DefaultFloorY = 0f;
        public const float DefaultPlatformTopY = 3.75f;
        private const float PlatformSnapToleranceY = 0.12f;

        private static readonly Color Stage0RimColor = new Color(0.42f, 0.88f, 1.00f, 0.16f);
        private static readonly Color Stage2RimColor = new Color(0.62f, 0.48f, 1.00f, 0.24f);
        private static readonly Color Stage3RimColor = new Color(0.86f, 0.42f, 1.00f, 0.32f);
        private static readonly Color Phase2Stage2ARimColor = new Color(0.820f, 0.184f, 0.247f, 0.30f); // #D12F3F Eclipse Crimson
        private static readonly Color Phase2Stage2BRimColor = new Color(0.965f, 0.624f, 0.000f, 0.36f); // #F69F00 Molten Overdrive Gold

        [Header("Targets & Renderers")]
        [SerializeField] private Transform _target;
        [SerializeField] private SpriteRenderer _shadowRenderer;
        [SerializeField] private SpriteRenderer _stageRimRenderer;
        [SerializeField] private DeathBossController _bossStageSource;
        [SerializeField] private DeathPhase2Controller _phase2StageSource;

        private bool _forceHiddenOverride;

        [Header("Surface Anchoring")]
        [SerializeField] private float _floorY = DefaultFloorY;
        [SerializeField] private float _platformTopY = DefaultPlatformTopY;
        [SerializeField] private bool _usePlatformAnchoring = true;
        [SerializeField] private Vector2[] _platformXRanges =
        {
            new Vector2(-8.5f, -2.5f),
            new Vector2(2.5f, 8.5f)
        };
        [SerializeField] private float _targetFootOffsetY = 0f;
        [SerializeField] private float _surfaceOffsetY = 0.04f;

        [Header("Appearance & Height Falloff")]
        [SerializeField] private Vector2 _groundedScale = new Vector2(0.50f, 0.11f);
        [SerializeField, Range(0.2f, 1f)] private float _minScaleFactor = 0.48f;
        [SerializeField, Range(0f, 1f)] private float _groundedAlpha = 0.62f;
        [SerializeField, Range(0f, 1f)] private float _minAlpha = 0.14f;
        [SerializeField, Min(0.5f)] private float _maxHeightUnits = 6.0f;
        [SerializeField] private Color _baseColor = new Color(0.03f, 0.04f, 0.08f, 1f);

        public Transform Target => _target;
        public SpriteRenderer ShadowRenderer => _shadowRenderer;
        public SpriteRenderer StageRimRenderer => _stageRimRenderer;

        private void Awake()
        {
            if (_shadowRenderer == null)
            {
                TryGetComponent(out _shadowRenderer);
            }
        }

        private void OnEnable()
        {
            SyncNow(Time.unscaledTime);
        }

        private void LateUpdate()
        {
            if (MenuPauseState.IsPaused)
            {
                return;
            }

            SyncNow(Time.unscaledTime);
        }

        public void Configure(
            Transform target,
            SpriteRenderer shadowRenderer,
            float floorY,
            float platformTopY,
            bool usePlatformAnchoring,
            float targetFootOffsetY,
            Vector2 groundedScale,
            float groundedAlpha,
            float minAlpha,
            float maxHeightUnits,
            Color baseColor,
            DeathBossController bossStageSource = null,
            SpriteRenderer stageRimRenderer = null)
        {
            _target = target;
            _shadowRenderer = shadowRenderer;
            _floorY = floorY;
            _platformTopY = platformTopY;
            _usePlatformAnchoring = usePlatformAnchoring;
            _targetFootOffsetY = targetFootOffsetY;
            _groundedScale = groundedScale;
            _groundedAlpha = Mathf.Clamp01(groundedAlpha);
            _minAlpha = Mathf.Clamp01(minAlpha);
            _maxHeightUnits = Mathf.Max(0.5f, maxHeightUnits);
            _baseColor = baseColor;
            _bossStageSource = bossStageSource;
            _stageRimRenderer = stageRimRenderer;
            SyncNow(0f);
        }

        public void SetPhase2Source(DeathPhase2Controller phase2Source)
        {
            _phase2StageSource = phase2Source;
        }

        public void SetHiddenOverride(bool hidden)
        {
            _forceHiddenOverride = hidden;
            SyncNow(0f);
        }

        public void SyncNow(float unscaledTime = 0f)
        {
            if (_shadowRenderer == null)
            {
                return;
            }

            // Dynamically switch target to Boss Death Phase 2 once Phase 2 is active and visible,
            // without letting an unawakened/hidden Phase 2 suppress Phase 1's shadow in Beats E1-E3.
            bool usePhase2Target = _phase2StageSource != null &&
                _phase2StageSource.gameObject.activeInHierarchy &&
                _phase2StageSource.Context != null &&
                !_phase2StageSource.Context.IsBossVisualHidden;

            Transform activeTarget = usePhase2Target ? _phase2StageSource.transform : _target;
            float footOffsetY = usePhase2Target ? 2.1875f : _targetFootOffsetY;

            bool targetVisible = !_forceHiddenOverride && activeTarget != null && activeTarget.gameObject.activeInHierarchy;
            if (targetVisible && !usePhase2Target && _bossStageSource != null && _bossStageSource.Context != null && _bossStageSource.Context.IsBossVisualHidden)
            {
                targetVisible = false;
            }

            if (!targetVisible)
            {
                _shadowRenderer.enabled = false;
                if (_stageRimRenderer != null)
                {
                    _stageRimRenderer.enabled = false;
                }

                return;
            }

            Vector3 targetPos = activeTarget.position;
            float footY = targetPos.y - footOffsetY;
            float surfaceY = ResolveSurfaceY(targetPos.x, footY);
            float heightAboveSurface = Mathf.Max(0f, footY - surfaceY);
            float heightRatio = Mathf.Clamp01(heightAboveSurface / Mathf.Max(0.5f, _maxHeightUnits));

            float scaleFactor = Mathf.Lerp(1f, _minScaleFactor, heightRatio);
            float alpha = Mathf.Lerp(_groundedAlpha, _minAlpha, heightRatio);

            Transform tr = transform;
            tr.position = new Vector3(targetPos.x, surfaceY + _surfaceOffsetY, tr.position.z);
            tr.localScale = new Vector3(_groundedScale.x * scaleFactor, _groundedScale.y * scaleFactor, 1f);

            Color col = _baseColor;
            col.a = alpha;
            _shadowRenderer.color = col;
            _shadowRenderer.enabled = alpha > 0.01f;

            UpdateStageRim(unscaledTime, heightRatio, usePhase2Target);
        }

        private float ResolveSurfaceY(float worldX, float footY)
        {
            if (_usePlatformAnchoring &&
                _platformXRanges != null &&
                footY >= _platformTopY - PlatformSnapToleranceY)
            {
                for (int i = 0; i < _platformXRanges.Length; i++)
                {
                    Vector2 span = _platformXRanges[i];
                    if (worldX >= span.x && worldX <= span.y)
                    {
                        return _platformTopY;
                    }
                }
            }

            return _floorY;
        }

        private void UpdateStageRim(float unscaledTime, float heightRatio, bool usePhase2Target)
        {
            if (_stageRimRenderer == null)
            {
                return;
            }

            if (usePhase2Target && _phase2StageSource != null && _phase2StageSource.Context != null)
            {
                if (_phase2StageSource.Context.IsBossCorpseOnGround)
                {
                    _stageRimRenderer.enabled = false;
                    return;
                }
            }
            else if (!usePhase2Target &&
                _bossStageSource != null &&
                _bossStageSource.Context != null &&
                _bossStageSource.Context.IsBossCorpseOnGround)
            {
                _stageRimRenderer.enabled = false;
                return;
            }

            int stage;
            Color rimColor;
            if (usePhase2Target && _phase2StageSource != null && _phase2StageSource.Context != null)
            {
                bool isOverdrive = _phase2StageSource.Context.CurrentStage == DeathPhase2Stage.Stage2B;
                stage = isOverdrive ? 3 : 2;
                rimColor = isOverdrive ? Phase2Stage2BRimColor : Phase2Stage2ARimColor;
            }
            else
            {
                stage = _bossStageSource != null ? _bossStageSource.CurrentStage : 0;
                rimColor = stage >= 3
                    ? Stage3RimColor
                    : (stage >= 2 ? Stage2RimColor : Stage0RimColor);
            }

            // Gentle 1.1 Hz breathing pulse (well below 3 Hz photosafe cap)
            float pulse = 0.85f + 0.15f * Mathf.Sin(unscaledTime * 6.9115f);
            float stageBoost = stage >= 1 ? 1.0f : 0.65f;
            rimColor.a *= pulse * stageBoost * Mathf.Lerp(1.0f, 0.45f, heightRatio);

            _stageRimRenderer.color = rimColor;
            _stageRimRenderer.enabled = _shadowRenderer.enabled && rimColor.a > 0.01f;
        }
    }
}
