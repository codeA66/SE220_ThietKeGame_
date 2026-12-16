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
        private const int ConvergingArcCount = 6;
        private const int ConvergingArcPoints = 9;
        private const int SwirlArcCount = 4;
        private const int SwirlArcPoints = 10;
        private const float MaxPulseHz = 2.0f;

        private static readonly Color BurstCoreColor = new Color(1.00f, 0.976f, 0.890f, 0.96f);   // #FFF9E3
        private static readonly Color BurstRimColor = new Color(0.840f, 0.190f, 0.250f, 0.90f);    // #D63040
        private static readonly Color BurstGoldColor = new Color(0.960f, 0.720f, 0.300f, 0.88f);   // #F5B84D

        [SerializeField] private LineRenderer _lineRenderer;
        [SerializeField] private SpriteRenderer _dangerFillRenderer;

        private readonly Vector3[] _ringPoints = new Vector3[RingVertexCount];
        private readonly Vector3[] _arcScratch = new Vector3[ConvergingArcPoints];
        private readonly Vector3[] _swirlScratch = new Vector3[SwirlArcPoints];
        private readonly LineRenderer[] _convergingArcs = new LineRenderer[ConvergingArcCount];
        private readonly LineRenderer[] _swirlArcs = new LineRenderer[SwirlArcCount];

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
        private Material _additiveMaterial;
        private bool _visualRigBuilt;

        private Action<EclipseSafeRingOverlay> _poolRelease;
        private Vector2 _center;
        private float _groundY;
        private Color _baseRingColor = new Color(0.88f, 0.16f, 0.17f, 0.90f);
        private float _radiusUnits = 2.6f;
        private float _durationSeconds = 0.40f;
        private float _elapsed;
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
            _radiusUnits = Mathf.Max(0.15f, radiusUnits);
            _durationSeconds = Mathf.Max(0.02f, durationSeconds);
            _elapsed = 0f;

            Vector3 worldCenter = new Vector3(center.x, center.y, transform.position.z);
            transform.position = worldCenter;

            RebuildRingPoints(_ringPoints, worldCenter, _radiusUnits);

            // Pure diegetic windup: keep outer perimeter hoop, hatched danger disc, safe perimeter decal,
            // and contracting countdown ring OFF — swirling storm lightning communicates the radius organically.
            if (_lineRenderer != null)
            {
                _lineRenderer.useWorldSpace = true;
                _lineRenderer.loop = true;
                _lineRenderer.positionCount = RingVertexCount;
                _lineRenderer.SetPositions(_ringPoints);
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

            for (int i = 0; i < SwirlArcCount; i++)
            {
                if (_swirlArcs[i] != null)
                {
                    _swirlArcs[i].enabled = false;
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

            // Keep MMO floor/UI ring decals strictly OFF during windup.
            if (_lineRenderer != null) _lineRenderer.enabled = false;
            if (_dangerFillRenderer != null) _dangerFillRenderer.enabled = false;
            if (_safeBoundaryRenderer != null) _safeBoundaryRenderer.enabled = false;
            if (_innerPressureRing != null) _innerPressureRing.enabled = false;
            if (_groundScorchRing != null) _groundScorchRing.enabled = false;

            // 6 intense radial crimson-gold storm tendrils pulling raw energy inward across the collapse radius.
            float outerArcR = _radiusUnits * Mathf.Lerp(1.04f, 0.94f, progress01);
            float innerArcR = _radiusUnits * Mathf.Lerp(0.56f, 0.12f, progress01);
            float swirlRad = progress01 * 2.15f;
            float angleStep = (Mathf.PI * 2f) / ConvergingArcCount;
            float flickerSign = ((int)(_elapsed * 12f) & 1) == 0 ? 1f : -1f;
            for (int a = 0; a < ConvergingArcCount; a++)
            {
                LineRenderer arc = _convergingArcs[a];
                if (arc == null) continue;
                float baseAngle = a * angleStep + swirlRad + (a % 2 == 0 ? 0.14f : -0.14f);
                for (int i = 0; i < ConvergingArcPoints; i++)
                {
                    float f = (float)i / (ConvergingArcPoints - 1);
                    float r = Mathf.Lerp(outerArcR, innerArcR, f);
                    float spiralTwist = Mathf.Sin(f * Mathf.PI) * Mathf.Lerp(0.24f, 0.44f, progress01);
                    float ang = baseAngle + spiralTwist;
                    float jagAmp = Mathf.Lerp(0.14f, 0.28f, progress01);
                    float jag = (i == 0 || i == ConvergingArcPoints - 1)
                        ? 0f
                        : (((i % 2 == 0) ? jagAmp : -jagAmp * 0.85f) * flickerSign * Mathf.Sin(f * Mathf.PI));
                    float cos = Mathf.Cos(ang);
                    float sin = Mathf.Sin(ang);
                    _arcScratch[i] = new Vector3(
                        worldCenter.x + cos * r - sin * jag,
                        worldCenter.y + sin * r + cos * jag,
                        worldCenter.z);
                }

                arc.SetPositions(_arcScratch);
                arc.widthMultiplier = Mathf.Lerp(0.58f, 1.15f, progress01);
                Color startCol = Color.Lerp(_baseRingColor, BurstRimColor, 0.5f);
                startCol.a = Mathf.Lerp(0.32f, 0.78f, progress01) * pulse * glare;
                Color endCol = Color.Lerp(BurstGoldColor, BurstCoreColor, progress01);
                endCol.a = Mathf.Lerp(0.62f, 0.98f, progress01) * pulse * glare;
                arc.startColor = startCol;
                arc.endColor = endCol;
                arc.enabled = true;
            }

            // 4 fragmented, whipping crimson-gold orbital storm arcs swirling around the perimeter so the
            // blast radius reads organically from living storm lightning rather than a painted ring decal.
            float orbitStep = (Mathf.PI * 2f) / SwirlArcCount;
            float orbitSpin = -progress01 * 2.85f;
            float arcSpanRad = Mathf.Lerp(0.82f, 1.16f, progress01);
            for (int s = 0; s < SwirlArcCount; s++)
            {
                LineRenderer swirl = _swirlArcs[s];
                if (swirl == null) continue;
                float startAng = s * orbitStep + orbitSpin + (s % 2 == 0 ? 0.22f : -0.18f);
                float radialBand = _radiusUnits * ((s % 2 == 0)
                    ? Mathf.Lerp(0.98f, 0.84f, progress01)
                    : Mathf.Lerp(0.84f, 0.64f, progress01));
                for (int i = 0; i < SwirlArcPoints; i++)
                {
                    float f = (float)i / (SwirlArcPoints - 1);
                    float ang = startAng + f * arcSpanRad;
                    float env = Mathf.Sin(f * Mathf.PI);
                    float radialJag = (i == 0 || i == SwirlArcPoints - 1)
                        ? 0f
                        : (((i % 2 == 0) ? 0.24f : -0.22f) * flickerSign * env);
                    float r = Mathf.Max(0.25f, radialBand + radialJag);
                    _swirlScratch[i] = new Vector3(
                        worldCenter.x + Mathf.Cos(ang) * r,
                        worldCenter.y + Mathf.Sin(ang) * r,
                        worldCenter.z);
                }

                swirl.SetPositions(_swirlScratch);
                swirl.widthMultiplier = Mathf.Lerp(0.55f, 1.20f, progress01);
                Color headCol = Color.Lerp(BurstRimColor, BurstGoldColor, progress01 * 0.65f);
                headCol.a = Mathf.Lerp(0.45f, 0.94f, progress01) * pulse * glare;
                Color tailCol = BurstRimColor;
                tailCol.a = 0.08f * glare;
                swirl.startColor = tailCol;
                swirl.endColor = headCol;
                swirl.enabled = true;
            }

            // Soft organic floor heat glow beneath the gathering storm core (no painted floor ring).
            Vector3 floorAnchor = new Vector3(_center.x, _groundY + 0.08f, transform.position.z);
            if (_groundScorchGlow != null)
            {
                _groundScorchGlow.transform.position = floorAnchor;
                float gw = _radiusUnits * Mathf.Lerp(0.95f, 1.55f, progress01);
                _groundScorchGlow.transform.localScale = new Vector3(gw, gw * 0.26f, 1f);
                Color gc = Color.Lerp(BurstRimColor, BurstGoldColor, progress01 * 0.4f);
                gc.a = Mathf.Lerp(0.14f, 0.34f, progress01) * pulse * glare;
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

            // Keep hatched danger disc, painted safe perimeter, and countdown ring OFF even on burst.
            if (_dangerFillRenderer != null) _dangerFillRenderer.enabled = false;
            if (_safeBoundaryRenderer != null) _safeBoundaryRenderer.enabled = false;
            if (_innerPressureRing != null) _innerPressureRing.enabled = false;

            // Jagged crimson-gold blast shockwave expanding cleanly and dissipating quadratically.
            float shockOuterR = _radiusUnits * Mathf.Lerp(0.22f, 0.98f, expand);
            RebuildCracklingRingPoints(_ringPoints, worldCenter, shockOuterR, crackleAmp: 0.22f * (1f - expand * 0.45f), phase: _burstElapsed * 6.0f);
            if (_lineRenderer != null)
            {
                _lineRenderer.SetPositions(_ringPoints);
                _lineRenderer.widthMultiplier = Mathf.Lerp(1.15f, 0.20f, expand);
                Color c = Color.Lerp(BurstCoreColor, BurstRimColor, expand * 0.72f);
                c.a = 0.95f * coreAlpha;
                _lineRenderer.startColor = c;
                _lineRenderer.endColor = c;
                _lineRenderer.enabled = coreAlpha > 0.01f;
            }

            if (_burstFlashRenderer != null)
            {
                float flashScaleUnits = _radiusUnits * Mathf.Lerp(0.65f, 1.50f, expand);
                _burstFlashRenderer.transform.position = worldCenter;
                _burstFlashRenderer.transform.localScale = new Vector3(flashScaleUnits, flashScaleUnits, 1f);
                Color c = Color.Lerp(BurstCoreColor, BurstRimColor, expand * 0.7f);
                c.a = 0.42f * glareAlpha;
                _burstFlashRenderer.color = c;
                _burstFlashRenderer.enabled = glareAlpha > 0.01f;
            }

            // Grounded FloorY blast scorch flash + bounce glow
            Vector3 floorAnchor = new Vector3(_center.x, _groundY + 0.08f, transform.position.z);
            if (_groundScorchRing != null)
            {
                _groundScorchRing.transform.position = floorAnchor;
                float fw = _radiusUnits * Mathf.Lerp(0.90f, 2.15f, expand);
                _groundScorchRing.transform.localScale = new Vector3(fw, fw * 0.24f, 1f);
                Color fc = Color.Lerp(BurstCoreColor, BurstRimColor, expand * 0.7f);
                fc.a = 0.88f * coreAlpha;
                _groundScorchRing.color = fc;
                _groundScorchRing.enabled = coreAlpha > 0.01f;
            }

            if (_groundScorchGlow != null)
            {
                _groundScorchGlow.transform.position = floorAnchor;
                float gw = _radiusUnits * Mathf.Lerp(1.20f, 2.45f, expand);
                _groundScorchGlow.transform.localScale = new Vector3(gw, gw * 0.34f, 1f);
                Color gc = Color.Lerp(BurstGoldColor, BurstRimColor, expand * 0.6f);
                gc.a = 0.44f * glareAlpha;
                _groundScorchGlow.color = gc;
                _groundScorchGlow.enabled = glareAlpha > 0.01f;
            }

            // 6 crackling radial lightning forks snapping violently outward across the blast radius
            float spokeTailR = _radiusUnits * Mathf.Lerp(0.06f, 0.56f, expand);
            float spokeHeadR = _radiusUnits * Mathf.Lerp(0.36f, 1.04f, expand);
            float angleStep = (Mathf.PI * 2f) / ConvergingArcCount;
            for (int a = 0; a < ConvergingArcCount; a++)
            {
                LineRenderer arc = _convergingArcs[a];
                if (arc == null) continue;
                float ang = a * angleStep + 0.26f;
                float cos = Mathf.Cos(ang);
                float sin = Mathf.Sin(ang);
                for (int i = 0; i < ConvergingArcPoints; i++)
                {
                    float f = (float)i / (ConvergingArcPoints - 1);
                    float r = Mathf.Lerp(spokeTailR, spokeHeadR, f);
                    float jag = (i == 0 || i == ConvergingArcPoints - 1) ? 0f : ((i % 2 == 0 ? 0.24f : -0.24f) * (1f - f * 0.45f));
                    _arcScratch[i] = new Vector3(
                        worldCenter.x + cos * r - sin * jag,
                        worldCenter.y + sin * r + cos * jag,
                        worldCenter.z);
                }

                arc.SetPositions(_arcScratch);
                arc.widthMultiplier = Mathf.Lerp(1.25f, 0.24f, expand);
                Color tailCol = BurstRimColor;
                tailCol.a = 0f;
                Color headCol = BurstCoreColor;
                headCol.a = coreAlpha;
                arc.startColor = tailCol;
                arc.endColor = headCol;
                arc.enabled = coreAlpha > 0.01f;
            }

            // 4 orbital storm ribbons shredding outward with the shockwave
            float swirlStep = (Mathf.PI * 2f) / SwirlArcCount;
            float burstBandR = _radiusUnits * Mathf.Lerp(0.45f, 1.12f, expand);
            for (int s = 0; s < SwirlArcCount; s++)
            {
                LineRenderer swirl = _swirlArcs[s];
                if (swirl == null) continue;
                float startAng = s * swirlStep + expand * 1.1f;
                for (int i = 0; i < SwirlArcPoints; i++)
                {
                    float f = (float)i / (SwirlArcPoints - 1);
                    float ang = startAng + f * 0.95f;
                    float jag = (i == 0 || i == SwirlArcPoints - 1) ? 0f : ((i % 2 == 0 ? 0.22f : -0.22f) * (1f - expand * 0.5f));
                    float r = Mathf.Max(0.20f, burstBandR + jag);
                    _swirlScratch[i] = new Vector3(
                        worldCenter.x + Mathf.Cos(ang) * r,
                        worldCenter.y + Mathf.Sin(ang) * r,
                        worldCenter.z);
                }

                swirl.SetPositions(_swirlScratch);
                swirl.widthMultiplier = Mathf.Lerp(1.10f, 0.20f, expand);
                Color cStart = BurstRimColor;
                cStart.a = 0.20f * glareAlpha;
                Color cEnd = BurstGoldColor;
                cEnd.a = 0.92f * coreAlpha;
                swirl.startColor = cStart;
                swirl.endColor = cEnd;
                swirl.enabled = coreAlpha > 0.01f;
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
                _convergingArcs[i] = CreateChildLine($"ConvergingArc_{i}", arcMat, sortingLayerId, 15, 0.14f, 0.20f, ConvergingArcPoints, loop: false);
                _convergingArcs[i].textureMode = LineTextureMode.Stretch;
            }

            for (int i = 0; i < SwirlArcCount; i++)
            {
                _swirlArcs[i] = CreateChildLine($"SwirlStormArc_{i}", arcMat, sortingLayerId, 16, 0.08f, 0.22f, SwirlArcPoints, loop: false);
                _swirlArcs[i].textureMode = LineTextureMode.Stretch;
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

            if (_lineRenderer != null && arcMat != null)
            {
                _lineRenderer.sharedMaterial = arcMat;
                _lineRenderer.textureMode = LineTextureMode.Stretch;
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

            for (int i = 0; i < SwirlArcCount; i++)
            {
                if (_swirlArcs[i] != null && arcMat != null)
                {
                    _swirlArcs[i].sharedMaterial = arcMat;
                    _swirlArcs[i].textureMode = LineTextureMode.Stretch;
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
