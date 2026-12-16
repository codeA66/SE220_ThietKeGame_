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
        private const int ConvergingArcCount = 4;
        private const int ConvergingArcPoints = 9;
        private const float MaxPulseHz = 2.0f;

        private static readonly Color BurstCoreColor = new Color(1.00f, 0.976f, 0.890f, 0.96f);   // #FFF9E3
        private static readonly Color BurstRimColor = new Color(0.840f, 0.190f, 0.250f, 0.90f);    // #D63040
        private static readonly Color BurstGoldColor = new Color(0.960f, 0.720f, 0.300f, 0.88f);   // #F5B84D

        [SerializeField] private LineRenderer _lineRenderer;
        [SerializeField] private SpriteRenderer _dangerFillRenderer;

        private readonly Vector3[] _ringPoints = new Vector3[RingVertexCount];
        private readonly Vector3[] _innerRingPoints = new Vector3[RingVertexCount];
        private readonly Vector3[] _arcScratch = new Vector3[ConvergingArcPoints];
        private readonly LineRenderer[] _convergingArcs = new LineRenderer[ConvergingArcCount];

        private LineRenderer _innerPressureRing;
        private SpriteRenderer _safeBoundaryRenderer;
        private SpriteRenderer _burstFlashRenderer;
        private SpriteRenderer _groundScorchRing;
        private SpriteRenderer _groundScorchGlow;
        private Sprite _hatchedDiscSprite;
        private Sprite _safeRingSprite;
        private Sprite _starburstSprite;
        private Material _lightningArcMaterial;
        private Material _fxAlphaMaterial;
        private Material _dashedRailMaterial;
        private Material _additiveMaterial;
        private bool _visualRigBuilt;

        private Action<EclipseSafeRingOverlay> _poolRelease;
        private Vector2 _center;
        private float _groundY;
        private Color _baseRingColor = new Color(0.88f, 0.16f, 0.17f, 0.90f);
        private float _radiusUnits = 2.6f;
        private float _durationSeconds = 0.40f;
        private float _elapsed;
        private bool _showDangerFill;
        private bool _isBursting;
        private float _burstDuration = 0.50f;
        private float _burstElapsed;
        private bool _isActiveInPool;
        private bool _isReturning;

        public bool AutoTickInUnityLifecycle { get; set; }
        public bool IsActiveInPool => _isActiveInPool;
        public bool IsBursting => _isBursting;
        public Vector2 Center => _center;
        public float RadiusUnits => _radiusUnits;
        public LineRenderer LineRenderer => _lineRenderer;
        public LineRenderer InnerPressureRing => _innerPressureRing;
        public SpriteRenderer DangerFillRenderer => _dangerFillRenderer;
        public SpriteRenderer SafeBoundaryRenderer => _safeBoundaryRenderer;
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

        internal void ConfigureVfxAssets(
            Sprite hatchedDiscSprite,
            Sprite safeRingSprite,
            Sprite starburstSprite,
            Material lightningArcMaterial,
            Material fxAlphaMaterial,
            Material dashedRailMaterial,
            Material additiveMaterial)
        {
            _hatchedDiscSprite = hatchedDiscSprite;
            _safeRingSprite = safeRingSprite;
            _starburstSprite = starburstSprite;
            _lightningArcMaterial = lightningArcMaterial;
            _fxAlphaMaterial = fxAlphaMaterial;
            _dashedRailMaterial = dashedRailMaterial;
            _additiveMaterial = additiveMaterial;
            ApplyConfiguredVfxAssets();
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
            _isBursting = false;
            _burstElapsed = 0f;
            _center = center;
            _groundY = Mathf.Max(0f, center.y - 1.5f);
            _baseRingColor = ringColor;
            _showDangerFill = showDangerFill;
            _radiusUnits = Mathf.Max(0.15f, radiusUnits);
            _durationSeconds = Mathf.Max(0.02f, durationSeconds);
            _elapsed = 0f;

            Vector3 worldCenter = new Vector3(center.x, center.y, transform.position.z);
            transform.position = worldCenter;

            RebuildRingPoints(_ringPoints, worldCenter, _radiusUnits);

            if (_lineRenderer != null)
            {
                _lineRenderer.useWorldSpace = true;
                _lineRenderer.loop = true;
                _lineRenderer.positionCount = RingVertexCount;
                _lineRenderer.SetPositions(_ringPoints);
                _lineRenderer.widthMultiplier = 1f;
                _lineRenderer.startColor = ringColor;
                _lineRenderer.endColor = ringColor;
                _lineRenderer.enabled = true;
            }

            if (_dangerFillRenderer != null)
            {
                Sprite discSprite = _hatchedDiscSprite != null ? _hatchedDiscSprite : Phase2VfxProceduralSprites.SoftRing;
                _dangerFillRenderer.sprite = discSprite;
                _dangerFillRenderer.enabled = showDangerFill;
                ApplySpriteDiameter(_dangerFillRenderer, discSprite, _radiusUnits * 2f);
                _dangerFillRenderer.color = new Color(ringColor.r, ringColor.g, ringColor.b, 0.34f);
            }

            if (_safeBoundaryRenderer != null)
            {
                Sprite safeSprite = _safeRingSprite != null ? _safeRingSprite : Phase2VfxProceduralSprites.SoftRing;
                _safeBoundaryRenderer.sprite = safeSprite;
                ApplySpriteDiameter(_safeBoundaryRenderer, safeSprite, _radiusUnits * 2f);
                _safeBoundaryRenderer.color = new Color(0.96f, 0.86f, 0.52f, 0.86f);
                _safeBoundaryRenderer.enabled = true;
            }

            if (_burstFlashRenderer != null)
            {
                _burstFlashRenderer.enabled = false;
            }

            ApplyWindupVisuals(0f);

            _isActiveInPool = true;
            if (!gameObject.activeSelf)
            {
                gameObject.SetActive(true);
            }
        }

        public void SetGroundY(float floorY)
        {
            _groundY = floorY;
            if (_isActiveInPool)
            {
                if (_isBursting)
                {
                    ApplyBurstVisuals(Mathf.Clamp01(_burstElapsed / Mathf.Max(0.10f, _burstDuration)));
                }
                else
                {
                    ApplyWindupVisuals(Mathf.Clamp01(_elapsed / Mathf.Max(0.02f, _durationSeconds)));
                }
            }
        }

        /// <summary>
        /// Transitions an active windup ring into a crimson-gold shockwave collapse burst
        /// that expands cleanly and dissipates via (1 - t)^2 quadratic decay.
        /// </summary>
        public void TriggerCollapseBurst(float burstDurationSeconds = 0.52f)
        {
            if (!_isActiveInPool || _isReturning)
            {
                return;
            }

            _isBursting = true;
            _burstDuration = Mathf.Max(0.10f, burstDurationSeconds);
            _burstElapsed = 0f;
            ApplyBurstVisuals(0f);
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

            if (_isBursting)
            {
                _burstElapsed += dt;
                if (_burstElapsed >= _burstDuration)
                {
                    ReturnToPool();
                    return;
                }

                ApplyBurstVisuals(Mathf.Clamp01(_burstElapsed / _burstDuration));
                return;
            }

            _elapsed += dt;
            if (_elapsed >= _durationSeconds)
            {
                ReturnToPool();
                return;
            }

            ApplyWindupVisuals(Mathf.Clamp01(_elapsed / _durationSeconds));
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
            _isBursting = false;
            _burstElapsed = 0f;
            _elapsed = 0f;

            if (_lineRenderer != null)
            {
                _lineRenderer.enabled = false;
            }

            if (_dangerFillRenderer != null)
            {
                _dangerFillRenderer.enabled = false;
            }

            if (_safeBoundaryRenderer != null)
            {
                _safeBoundaryRenderer.enabled = false;
            }

            if (_innerPressureRing != null)
            {
                _innerPressureRing.enabled = false;
            }

            if (_burstFlashRenderer != null)
            {
                _burstFlashRenderer.enabled = false;
            }

            if (_groundScorchRing != null)
            {
                _groundScorchRing.enabled = false;
            }

            if (_groundScorchGlow != null)
            {
                _groundScorchGlow.enabled = false;
            }

            for (int i = 0; i < ConvergingArcCount; i++)
            {
                if (_convergingArcs[i] != null)
                {
                    _convergingArcs[i].enabled = false;
                }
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

        private void ApplyWindupVisuals(float progress01)
        {
            Vector3 worldCenter = new Vector3(_center.x, _center.y, transform.position.z);
            float pulse = 0.84f + 0.16f * Mathf.Sin(_elapsed * (2f * Mathf.PI * MaxPulseHz));
            float glare = Mathf.Lerp(0.55f, 1.0f, Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale));

            // Razor-thin feathered outer perimeter wire (no thick flat vector hoop)
            if (_lineRenderer != null)
            {
                _lineRenderer.widthMultiplier = Mathf.Lerp(0.44f, 0.68f, progress01);
                Color outer = Color.Lerp(_baseRingColor, BurstGoldColor, progress01 * 0.35f);
                outer.a = Mathf.Clamp01(_baseRingColor.a * 0.78f * pulse * glare);
                _lineRenderer.startColor = outer;
                _lineRenderer.endColor = outer;
                _lineRenderer.enabled = true;
            }

            if (_dangerFillRenderer != null && _showDangerFill)
            {
                float haloDiameter = _radiusUnits * 2f * Mathf.Lerp(1.02f, 0.98f, progress01);
                ApplySpriteDiameter(_dangerFillRenderer, _dangerFillRenderer.sprite, haloDiameter);
                Color fillCol = Color.Lerp(_baseRingColor, BurstRimColor, progress01);
                fillCol.a = Mathf.Lerp(0.28f, 0.56f, progress01) * pulse * glare;
                _dangerFillRenderer.color = fillCol;
                _dangerFillRenderer.enabled = true;
            }

            if (_safeBoundaryRenderer != null)
            {
                float safeDiameter = _radiusUnits * 2f * Mathf.Lerp(1.04f, 1.00f, progress01);
                ApplySpriteDiameter(_safeBoundaryRenderer, _safeBoundaryRenderer.sprite, safeDiameter);
                Color safeCol = Color.Lerp(BurstGoldColor, BurstCoreColor, 0.35f + progress01 * 0.35f);
                safeCol.a = Mathf.Lerp(0.68f, 0.96f, progress01) * pulse * glare;
                _safeBoundaryRenderer.color = safeCol;
                _safeBoundaryRenderer.enabled = true;
            }

            // Contracting StormLightningArc2D inner timing ring (WCAG <= 2.0 Hz pulse)
            if (_innerPressureRing != null)
            {
                float contractRadius = _radiusUnits * Mathf.Lerp(0.94f, 0.16f, progress01 * progress01);
                RebuildCracklingRingPoints(_innerRingPoints, worldCenter, contractRadius, crackleAmp: 0.10f * (1f - progress01 * 0.4f), phase: _elapsed * (2f * Mathf.PI * MaxPulseHz));
                _innerPressureRing.SetPositions(_innerRingPoints);
                _innerPressureRing.widthMultiplier = Mathf.Lerp(0.55f, 1.05f, progress01);
                Color inner = Color.Lerp(BurstGoldColor, BurstCoreColor, progress01);
                inner.a = Mathf.Lerp(0.52f, 0.95f, progress01) * pulse * glare;
                _innerPressureRing.startColor = inner;
                _innerPressureRing.endColor = inner;
                _innerPressureRing.enabled = true;
            }

            // 4 crackling lightning convergence tendrils pulling energy inward to collapse core
            float outerArcR = _radiusUnits * 0.98f;
            float innerArcR = _radiusUnits * Mathf.Lerp(0.74f, 0.18f, progress01);
            float swirlRad = progress01 * 0.65f;
            for (int a = 0; a < ConvergingArcCount; a++)
            {
                LineRenderer arc = _convergingArcs[a];
                if (arc == null) continue;
                float baseAngle = (Mathf.PI * 0.25f) + a * (Mathf.PI * 0.5f) + swirlRad;
                for (int i = 0; i < ConvergingArcPoints; i++)
                {
                    float f = (float)i / (ConvergingArcPoints - 1);
                    float r = Mathf.Lerp(outerArcR, innerArcR, f);
                    float ang = baseAngle + Mathf.Sin(f * Mathf.PI) * 0.22f;
                    float jag = (i == 0 || i == ConvergingArcPoints - 1) ? 0f : ((i % 2 == 0 ? 0.18f : -0.16f) * Mathf.Sin(f * Mathf.PI));
                    float cos = Mathf.Cos(ang);
                    float sin = Mathf.Sin(ang);
                    _arcScratch[i] = new Vector3(
                        worldCenter.x + cos * r - sin * jag,
                        worldCenter.y + sin * r + cos * jag,
                        worldCenter.z);
                }

                arc.SetPositions(_arcScratch);
                arc.widthMultiplier = Mathf.Lerp(0.48f, 0.92f, progress01);
                Color startCol = BurstRimColor;
                startCol.a = Mathf.Lerp(0.28f, 0.68f, progress01) * glare;
                Color endCol = BurstCoreColor;
                endCol.a = Mathf.Lerp(0.58f, 0.95f, progress01) * glare;
                arc.startColor = startCol;
                arc.endColor = endCol;
                arc.enabled = true;
            }

            // Grounded FloorY rune/scorch preview ring beneath collapse center
            Vector3 floorAnchor = new Vector3(_center.x, _groundY + 0.08f, transform.position.z);
            if (_groundScorchRing != null)
            {
                _groundScorchRing.transform.position = floorAnchor;
                float fw = _radiusUnits * Mathf.Lerp(1.65f, 1.32f, progress01);
                _groundScorchRing.transform.localScale = new Vector3(fw, fw * 0.24f, 1f);
                Color fc = Color.Lerp(BurstRimColor, BurstGoldColor, progress01 * 0.5f);
                fc.a = Mathf.Lerp(0.24f, 0.62f, progress01) * pulse * glare;
                _groundScorchRing.color = fc;
                _groundScorchRing.enabled = true;
            }

            if (_groundScorchGlow != null)
            {
                _groundScorchGlow.transform.position = floorAnchor;
                float gw = _radiusUnits * Mathf.Lerp(1.30f, 1.75f, progress01);
                _groundScorchGlow.transform.localScale = new Vector3(gw, gw * 0.32f, 1f);
                Color gc = BurstRimColor;
                gc.a = Mathf.Lerp(0.10f, 0.24f, progress01) * pulse * glare;
                _groundScorchGlow.color = gc;
                _groundScorchGlow.enabled = true;
            }
        }

        private void ApplyBurstVisuals(float t)
        {
            Vector3 worldCenter = new Vector3(_center.x, _center.y, transform.position.z);
            float decay = (1f - t) * (1f - t);
            float expand = 1f - decay;
            float flashScale = Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale);
            float coreAlpha = decay * Mathf.Lerp(0.55f, 1.0f, flashScale);
            float glareAlpha = decay * flashScale;

            // Keep outer shock edge crisp, thin & bounded inside arena framing (never thick cream hoop clipping Boss HP bar!)
            float shockOuterR = _radiusUnits * Mathf.Lerp(0.24f, 0.92f, expand);
            RebuildRingPoints(_ringPoints, worldCenter, shockOuterR);
            if (_lineRenderer != null)
            {
                _lineRenderer.SetPositions(_ringPoints);
                _lineRenderer.widthMultiplier = Mathf.Lerp(0.88f, 0.18f, expand);
                Color c = Color.Lerp(BurstCoreColor, BurstGoldColor, expand);
                c.a = 0.92f * coreAlpha;
                _lineRenderer.startColor = c;
                _lineRenderer.endColor = c;
                _lineRenderer.enabled = coreAlpha > 0.01f;
            }

            // Crackling jagged crimson-gold inner shockwave ring
            if (_innerPressureRing != null)
            {
                float trailR = _radiusUnits * Mathf.Lerp(0.14f, 0.80f, expand);
                RebuildCracklingRingPoints(_innerRingPoints, worldCenter, trailR, crackleAmp: 0.16f * (1f - expand * 0.5f), phase: _burstElapsed * 4.0f);
                _innerPressureRing.SetPositions(_innerRingPoints);
                _innerPressureRing.widthMultiplier = Mathf.Lerp(0.95f, 0.20f, expand);
                Color c = Color.Lerp(BurstGoldColor, BurstRimColor, expand);
                c.a = 0.82f * glareAlpha;
                _innerPressureRing.startColor = c;
                _innerPressureRing.endColor = c;
                _innerPressureRing.enabled = glareAlpha > 0.01f;
            }

            // Crisp pixel shockwave ring expansion (bounded inside arena framing)
            if (_dangerFillRenderer != null)
            {
                float fillDiameter = _radiusUnits * 2f * Mathf.Lerp(0.32f, 0.96f, expand);
                ApplySpriteDiameter(_dangerFillRenderer, _dangerFillRenderer.sprite, fillDiameter);
                Color c = Color.Lerp(BurstGoldColor, BurstRimColor, expand * 0.75f);
                c.a = 0.56f * glareAlpha;
                _dangerFillRenderer.color = c;
                _dangerFillRenderer.enabled = glareAlpha > 0.01f;
            }

            if (_safeBoundaryRenderer != null)
            {
                float boundaryDiameter = _radiusUnits * 2f * Mathf.Lerp(0.92f, 1.06f, expand);
                ApplySpriteDiameter(_safeBoundaryRenderer, _safeBoundaryRenderer.sprite, boundaryDiameter);
                Color c = Color.Lerp(BurstCoreColor, BurstGoldColor, expand);
                c.a = 0.78f * coreAlpha;
                _safeBoundaryRenderer.color = c;
                _safeBoundaryRenderer.enabled = coreAlpha > 0.01f;
            }

            if (_burstFlashRenderer != null)
            {
                float flashScaleUnits = _radiusUnits * Mathf.Lerp(0.55f, 1.38f, expand);
                _burstFlashRenderer.transform.position = worldCenter;
                _burstFlashRenderer.transform.localScale = new Vector3(flashScaleUnits, flashScaleUnits, 1f);
                Color c = Color.Lerp(BurstCoreColor, BurstRimColor, expand * 0.7f);
                c.a = 0.30f * glareAlpha;
                _burstFlashRenderer.color = c;
                _burstFlashRenderer.enabled = glareAlpha > 0.01f;
            }

            // Grounded FloorY blast scorch ring + floor bounce glow
            Vector3 floorAnchor = new Vector3(_center.x, _groundY + 0.08f, transform.position.z);
            if (_groundScorchRing != null)
            {
                _groundScorchRing.transform.position = floorAnchor;
                float fw = _radiusUnits * Mathf.Lerp(0.85f, 2.05f, expand);
                _groundScorchRing.transform.localScale = new Vector3(fw, fw * 0.24f, 1f);
                Color fc = Color.Lerp(BurstCoreColor, BurstRimColor, expand * 0.7f);
                fc.a = 0.88f * coreAlpha;
                _groundScorchRing.color = fc;
                _groundScorchRing.enabled = coreAlpha > 0.01f;
            }

            if (_groundScorchGlow != null)
            {
                _groundScorchGlow.transform.position = floorAnchor;
                float gw = _radiusUnits * Mathf.Lerp(1.15f, 2.35f, expand);
                _groundScorchGlow.transform.localScale = new Vector3(gw, gw * 0.34f, 1f);
                Color gc = Color.Lerp(BurstGoldColor, BurstRimColor, expand * 0.6f);
                gc.a = 0.36f * glareAlpha;
                _groundScorchGlow.color = gc;
                _groundScorchGlow.enabled = glareAlpha > 0.01f;
            }

            // 4 crackling radial lightning forks snapping outward across the blast radius
            float spokeTailR = _radiusUnits * Mathf.Lerp(0.06f, 0.58f, expand);
            float spokeHeadR = _radiusUnits * Mathf.Lerp(0.32f, 0.94f, expand);
            for (int a = 0; a < ConvergingArcCount; a++)
            {
                LineRenderer arc = _convergingArcs[a];
                if (arc == null) continue;
                float ang = (Mathf.PI * 0.25f) + a * (Mathf.PI * 0.5f);
                float cos = Mathf.Cos(ang);
                float sin = Mathf.Sin(ang);
                for (int i = 0; i < ConvergingArcPoints; i++)
                {
                    float f = (float)i / (ConvergingArcPoints - 1);
                    float r = Mathf.Lerp(spokeTailR, spokeHeadR, f);
                    float jag = (i == 0 || i == ConvergingArcPoints - 1) ? 0f : ((i % 2 == 0 ? 0.20f : -0.20f) * (1f - f * 0.5f));
                    _arcScratch[i] = new Vector3(
                        worldCenter.x + cos * r - sin * jag,
                        worldCenter.y + sin * r + cos * jag,
                        worldCenter.z);
                }

                arc.SetPositions(_arcScratch);
                arc.widthMultiplier = Mathf.Lerp(1.05f, 0.22f, expand);
                Color tailCol = BurstRimColor;
                tailCol.a = 0f;
                Color headCol = BurstCoreColor;
                headCol.a = coreAlpha;
                arc.startColor = tailCol;
                arc.endColor = headCol;
                arc.enabled = coreAlpha > 0.01f;
            }
        }

        private static void RebuildCracklingRingPoints(Vector3[] buffer, Vector3 worldCenter, float radius, float crackleAmp, float phase)
        {
            float step = (Mathf.PI * 2f) / RingSegmentCount;
            for (int i = 0; i < RingVertexCount; i++)
            {
                float angle = i * step;
                float jag = (i == 0 || i == RingSegmentCount)
                    ? 0f
                    : ((i % 2 == 0 ? 1f : -1f) * crackleAmp * (0.55f + 0.45f * Mathf.Sin(angle * 6f + phase)));
                float r = Mathf.Max(0.08f, radius + jag);
                buffer[i] = new Vector3(
                    worldCenter.x + Mathf.Cos(angle) * r,
                    worldCenter.y + Mathf.Sin(angle) * r,
                    worldCenter.z);
            }
        }

        private static void RebuildRingPoints(Vector3[] buffer, Vector3 worldCenter, float radius)
        {
            float step = (Mathf.PI * 2f) / RingSegmentCount;
            for (int i = 0; i < RingVertexCount; i++)
            {
                float angle = i * step;
                buffer[i] = new Vector3(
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

            if (_visualRigBuilt)
            {
                return;
            }

            _visualRigBuilt = true;
            _lineRenderer.startWidth = 0.16f;
            _lineRenderer.endWidth = 0.16f;
            Material mat = _additiveMaterial != null ? _additiveMaterial : _lineRenderer.sharedMaterial;
            int sortingLayerId = _lineRenderer.sortingLayerID;

            if (_dangerFillRenderer == null)
            {
                _dangerFillRenderer = CreateChildSprite(
                    "DangerHatchedDisc",
                    _hatchedDiscSprite != null ? _hatchedDiscSprite : Phase2VfxProceduralSprites.SoftRing,
                    _fxAlphaMaterial != null ? _fxAlphaMaterial : mat,
                    sortingLayerId,
                    12);
            }

            _safeBoundaryRenderer = CreateChildSprite(
                "SafeBoundaryRing",
                _safeRingSprite != null ? _safeRingSprite : Phase2VfxProceduralSprites.SoftRing,
                _fxAlphaMaterial != null ? _fxAlphaMaterial : mat,
                sortingLayerId,
                14);

            Material arcMat = _lightningArcMaterial != null ? _lightningArcMaterial : mat;
            _innerPressureRing = CreateChildLine("InnerPressureRing", arcMat, sortingLayerId, 16, 0.20f, 0.20f, RingVertexCount, loop: true);
            _innerPressureRing.textureMode = LineTextureMode.Stretch;
            for (int i = 0; i < ConvergingArcCount; i++)
            {
                _convergingArcs[i] = CreateChildLine($"ConvergingArc_{i}", arcMat, sortingLayerId, 15, 0.12f, 0.18f, ConvergingArcPoints, loop: false);
                _convergingArcs[i].textureMode = LineTextureMode.Stretch;
            }

            var flashGo = new GameObject("CollapseBurstFlash") { layer = gameObject.layer };
            flashGo.transform.SetParent(transform, false);
            _burstFlashRenderer = flashGo.AddComponent<SpriteRenderer>();
            _burstFlashRenderer.sprite = _starburstSprite != null ? _starburstSprite : Phase2VfxProceduralSprites.SoftGlow;
            if (mat != null) _burstFlashRenderer.sharedMaterial = mat;
            _burstFlashRenderer.sortingLayerID = sortingLayerId;
            _burstFlashRenderer.sortingOrder = 16;
            _burstFlashRenderer.enabled = false;

            _groundScorchGlow = CreateChildSprite(
                "GroundScorchGlow",
                _starburstSprite != null ? _starburstSprite : Phase2VfxProceduralSprites.SoftGlow,
                mat,
                sortingLayerId,
                13);
            _groundScorchRing = CreateChildSprite(
                "GroundScorchRing",
                _safeRingSprite != null ? _safeRingSprite : Phase2VfxProceduralSprites.SoftRing,
                mat,
                sortingLayerId,
                17);

            ApplyConfiguredVfxAssets();
        }

        private void ApplyConfiguredVfxAssets()
        {
            if (!_visualRigBuilt)
            {
                return;
            }

            Material fallbackMat = _additiveMaterial != null
                ? _additiveMaterial
                : (_lineRenderer != null ? _lineRenderer.sharedMaterial : null);
            Material arcMat = _lightningArcMaterial != null ? _lightningArcMaterial : fallbackMat;
            Material alphaMat = _fxAlphaMaterial != null ? _fxAlphaMaterial : fallbackMat;

            if (_lineRenderer != null)
            {
                if (_dashedRailMaterial != null)
                {
                    _lineRenderer.sharedMaterial = _dashedRailMaterial;
                    _lineRenderer.textureMode = LineTextureMode.Tile;
                }
                else if (arcMat != null)
                {
                    _lineRenderer.sharedMaterial = arcMat;
                    _lineRenderer.textureMode = LineTextureMode.Stretch;
                }
            }

            if (_dangerFillRenderer != null)
            {
                if (_hatchedDiscSprite != null) _dangerFillRenderer.sprite = _hatchedDiscSprite;
                if (alphaMat != null) _dangerFillRenderer.sharedMaterial = alphaMat;
            }

            if (_safeBoundaryRenderer != null)
            {
                if (_safeRingSprite != null) _safeBoundaryRenderer.sprite = _safeRingSprite;
                if (alphaMat != null) _safeBoundaryRenderer.sharedMaterial = alphaMat;
            }

            if (_innerPressureRing != null && arcMat != null)
            {
                _innerPressureRing.sharedMaterial = arcMat;
                _innerPressureRing.textureMode = LineTextureMode.Stretch;
            }

            for (int i = 0; i < ConvergingArcCount; i++)
            {
                if (_convergingArcs[i] != null && arcMat != null)
                {
                    _convergingArcs[i].sharedMaterial = arcMat;
                    _convergingArcs[i].textureMode = LineTextureMode.Stretch;
                }
            }

            if (_burstFlashRenderer != null)
            {
                if (_starburstSprite != null) _burstFlashRenderer.sprite = _starburstSprite;
                if (fallbackMat != null) _burstFlashRenderer.sharedMaterial = fallbackMat;
            }

            if (_groundScorchGlow != null)
            {
                if (_starburstSprite != null) _groundScorchGlow.sprite = _starburstSprite;
                if (fallbackMat != null) _groundScorchGlow.sharedMaterial = fallbackMat;
            }

            if (_groundScorchRing != null)
            {
                if (_safeRingSprite != null) _groundScorchRing.sprite = _safeRingSprite;
                if (fallbackMat != null) _groundScorchRing.sharedMaterial = fallbackMat;
            }
        }

        private static void ApplySpriteDiameter(SpriteRenderer sr, Sprite sprite, float targetDiameterUnits)
        {
            if (sr == null)
            {
                return;
            }

            float spriteWidth = sprite != null ? sprite.bounds.size.x : 1f;
            float scale = spriteWidth > 1e-4f ? targetDiameterUnits / spriteWidth : targetDiameterUnits;
            sr.transform.localScale = new Vector3(scale, scale, 1f);
        }

        private SpriteRenderer CreateChildSprite(string name, Sprite sprite, Material mat, int sortingLayerId, int order)
        {
            var go = new GameObject(name) { layer = gameObject.layer };
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            if (mat != null) sr.sharedMaterial = mat;
            sr.sortingLayerID = sortingLayerId;
            sr.sortingOrder = order;
            sr.enabled = false;
            return sr;
        }

        private LineRenderer CreateChildLine(string name, Material mat, int sortingLayerId, int order, float startWidth, float endWidth, int count, bool loop)
        {
            var go = new GameObject(name) { layer = gameObject.layer };
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            if (mat != null) lr.sharedMaterial = mat;
            lr.sortingLayerID = sortingLayerId;
            lr.sortingOrder = order;
            lr.useWorldSpace = true;
            lr.loop = loop;
            lr.startWidth = startWidth;
            lr.endWidth = endWidth;
            lr.numCapVertices = 2;
            lr.numCornerVertices = 2;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.positionCount = count;
            lr.enabled = false;
            return lr;
        }
    }
}
