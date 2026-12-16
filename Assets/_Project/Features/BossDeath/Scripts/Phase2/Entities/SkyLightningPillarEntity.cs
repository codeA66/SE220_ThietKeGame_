using System;
using System.Collections.Generic;
using DeadCells.Combat;
using DeadCells.VFX;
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
        public const int ForkSegmentCount = 5;
        public const float DefaultWidthUnits = 2.2f;
        public const float DefaultHeightUnits = 15.0f;
        public const float DefaultActiveSeconds = 0.22f;
        public const float MaxTelegraphPulseHz = 2.0f;
        public const float MaxJitterWidthRatio = 0.13f;
        public const float PlayerHitStopSeconds = 0.045f;
        private const float SecondaryWaveGhostAlpha = 0.35f;

        private static readonly Color DarkBackingColor = new Color32(7, 4, 12, 232); // #07040C void backing

        // Phase 2 Crimson-Gold Eclipse palette (Wave A / default strike)
        private static readonly Color CoreBoltStartColor = new Color(1.00f, 0.976f, 0.902f, 1.0f);   // #FFF9E6
        private static readonly Color CoreBoltEndColor = new Color(1.00f, 0.820f, 0.400f, 1.0f);     // #FFD166
        private static readonly Color OuterCoronaStartColor = new Color(0.820f, 0.184f, 0.247f, 0.64f); // #D12F3F
        private static readonly Color OuterCoronaEndColor = new Color(0.851f, 0.655f, 0.290f, 0.44f);   // #D9A74A
        private static readonly Color ForkStartColor = new Color(1.00f, 0.840f, 0.440f, 0.92f);
        private static readonly Color ForkEndColor = new Color(0.820f, 0.184f, 0.247f, 0.0f);
        private static readonly Color ColumnBaseColor = new Color(0.860f, 0.340f, 0.280f, 0.22f);
        private static readonly Color GroundRingStrikeColor = new Color(1.00f, 0.900f, 0.560f, 0.92f);
        private static readonly Color GroundScorchStrikeColor = new Color(0.851f, 0.240f, 0.260f, 0.46f);

        // Telegraph palettes: Wave A (hot crimson-gold imminent) vs Wave B (distinct amber-violet pre-weave)
        private static readonly Color WaveASpineTop = new Color(1.00f, 0.930f, 0.720f, 0.78f);
        private static readonly Color WaveASpineBottom = new Color(0.950f, 0.320f, 0.260f, 0.92f);
        private static readonly Color WaveAEdgeTop = new Color(0.950f, 0.280f, 0.280f, 0.52f);
        private static readonly Color WaveAEdgeBottom = new Color(1.00f, 0.720f, 0.280f, 0.88f);
        private static readonly Color WaveAFloorColor = new Color(1.00f, 0.620f, 0.240f, 0.88f);

        private static readonly Color WaveBSpineTop = new Color(0.860f, 0.700f, 1.00f, 0.64f);
        private static readonly Color WaveBSpineBottom = new Color(0.760f, 0.460f, 1.00f, 0.78f);
        private static readonly Color WaveBEdgeTop = new Color(0.560f, 0.320f, 0.920f, 0.46f);
        private static readonly Color WaveBEdgeBottom = new Color(0.920f, 0.640f, 0.360f, 0.74f);
        private static readonly Color WaveBFloorColor = new Color(0.680f, 0.380f, 0.960f, 0.78f);

        // Deterministic cathedral stepped offsets (tight & vertical, zero sketchy scribbles)
        private static readonly float[] StepBiasA =
        {
            0f, -0.32f, 0.46f, -0.58f, 0.40f, -0.68f, 0.52f, -0.44f,
            0.62f, -0.48f, 0.38f, -0.34f, 0.26f, -0.18f, 0.10f, 0f
        };
        private static readonly float[] StepBiasB =
        {
            0f, 0.28f, -0.42f, 0.54f, -0.48f, 0.64f, -0.50f, 0.46f,
            -0.58f, 0.44f, -0.34f, 0.30f, -0.22f, 0.16f, -0.08f, 0f
        };

        [SerializeField] private LineRenderer _telegraphRenderer;
        [SerializeField] private LineRenderer _boltLineRenderer;
        [SerializeField] private BoxCollider2D _strikeCollider;
        [SerializeField] private Light2D _pillarLight;

        private readonly Vector3[] _boltPoints = new Vector3[BoltSegmentCount];
        private readonly Vector3[] _forkLeftPoints = new Vector3[ForkSegmentCount];
        private readonly Vector3[] _forkRightPoints = new Vector3[ForkSegmentCount];
        private readonly Collider2D[] _hitScratch = new Collider2D[8];
        private readonly HashSet<Health> _hitDedup = new HashSet<Health>(8);

        // Preallocated layered visual rig (built once in EnsureVisualRig, zero GC in Activate/Tick)
        private LineRenderer _telegraphEdgeLeft;
        private LineRenderer _telegraphEdgeRight;
        private LineRenderer _telegraphFloorBar;
        private LineRenderer _darkBackingBolt;
        private LineRenderer _outerCoronaBolt;
        private LineRenderer _forkLeft;
        private LineRenderer _forkRight;
        private SpriteRenderer _volumetricColumn;
        private SpriteRenderer _groundAnchorGlow;
        private SpriteRenderer _groundContactRing;
        private SpriteRenderer _zenithChevron;
        private Material _sharedAdditiveMaterial;
        private Material _lightningArcMaterial;
        private Material _darkBackingMaterial;
        private Material _dashedRailMaterial;
        private Material _fxAlphaMaterial;
        private Sprite _chevronSprite;
        private Sprite _starburstSprite;
        private BossDeathPhase2Data _data;
        private VfxSpawner _vfxSpawner;
        private HitStop _hitStop;
        private Action<float> _triggerHitStop;
        private bool _visualRigBuilt;

        private Action<SkyLightningPillarEntity> _poolRelease;
        private Action<Health, DamageInfo> _onHitTarget;
        private Action<SkyLightningPillarEntity> _onStrikeBegan;
        private IGameRandom _rng;
        private LayerMask _targetMask;
        private ContactFilter2D _contactFilter;

        private Vector2 _groundBasePosition;
        private float _widthUnits = DefaultWidthUnits;
        private float _heightUnits = DefaultHeightUnits;
        private float _telegraphTotal;
        private float _telegraphElapsed;
        private float _telegraphRemaining;
        private float _activeTotal;
        private float _activeRemaining;
        private int _damage = 26;
        private bool _isSecondaryWave;
        private bool _usedVariantB;
        private bool _isActiveInPool;
        private bool _isTelegraphing;
        private bool _isStriking;
        private bool _isReturning;

        public bool AutoTickInUnityLifecycle { get; set; }
        public bool IsActiveInPool => _isActiveInPool;
        public bool IsTelegraphing => _isTelegraphing;
        public bool IsStriking => _isStriking;
        public bool IsSecondaryWaveStyle => _isSecondaryWave;
        public float WidthUnits => _widthUnits;
        public float HeightUnits => _heightUnits;
        public Vector2 GroundBasePosition => _groundBasePosition;
        public BoxCollider2D StrikeCollider => _strikeCollider;
        public Light2D PillarLight => _pillarLight;
        public int BoltPointCapacity => _boltPoints.Length;
        public LineRenderer BoltLineRenderer => _boltLineRenderer;
        public LineRenderer DarkBackingBolt => _darkBackingBolt;
        public LineRenderer TelegraphEdgeLeft => _telegraphEdgeLeft;
        public LineRenderer TelegraphEdgeRight => _telegraphEdgeRight;
        public LineRenderer OuterCoronaBolt => _outerCoronaBolt;
        public LineRenderer ForkLeft => _forkLeft;
        public LineRenderer ForkRight => _forkRight;
        public SpriteRenderer VolumetricColumn => _volumetricColumn;
        public SpriteRenderer GroundContactRing => _groundContactRing;
        public SpriteRenderer ZenithChevron => _zenithChevron;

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

        internal void SetSharedAdditiveMaterial(Material additiveMaterial)
        {
            if (additiveMaterial == null)
            {
                return;
            }

            _sharedAdditiveMaterial = additiveMaterial;
            ApplySharedMaterialToRig();
        }

        internal void ConfigureVfxServices(
            Action<float> triggerHitStop,
            BossDeathPhase2Data data,
            VfxSpawner vfxSpawner,
            HitStop hitStop,
            Material lightningArcMaterial,
            Material darkBackingMaterial,
            Material dashedRailMaterial,
            Material fxAlphaMaterial,
            Material additiveMaterial,
            Sprite chevronSprite,
            Sprite starburstSprite)
        {
            _triggerHitStop = triggerHitStop;
            _data = data;
            _vfxSpawner = vfxSpawner;
            _hitStop = hitStop;
            if (lightningArcMaterial != null) _lightningArcMaterial = lightningArcMaterial;
            if (darkBackingMaterial != null) _darkBackingMaterial = darkBackingMaterial;
            if (dashedRailMaterial != null) _dashedRailMaterial = dashedRailMaterial;
            if (fxAlphaMaterial != null) _fxAlphaMaterial = fxAlphaMaterial;
            if (additiveMaterial != null) _sharedAdditiveMaterial = additiveMaterial;
            if (chevronSprite != null) _chevronSprite = chevronSprite;
            if (starburstSprite != null) _starburstSprite = starburstSprite;
            ApplySharedMaterialToRig();
        }

        /// <summary>
        /// Backward-compatible presentation hint distinguishing Stage 2B Wave A (hot crimson-gold imminent)
        /// from Wave B (distinct amber-violet pre-weave contour locking into crimson-gold as strike nears).
        /// Reset automatically on Activate() and ReturnToPool().
        /// </summary>
        public void SetTelegraphStyle(bool isSecondaryWave)
        {
            _isSecondaryWave = isSecondaryWave;
            if (_isActiveInPool && _isTelegraphing)
            {
                ApplyTelegraphVisuals();
            }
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
            _isSecondaryWave = false;
            _usedVariantB = false;
            _groundBasePosition = groundBasePosition;
            _widthUnits = Mathf.Max(0.25f, widthUnits);
            _heightUnits = Mathf.Max(1f, heightUnits);
            _telegraphTotal = Mathf.Max(0.01f, telegraphSeconds);
            _telegraphElapsed = 0f;
            _telegraphRemaining = _telegraphTotal;
            _activeTotal = Mathf.Max(0.02f, activeSeconds);
            _activeRemaining = _activeTotal;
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

            DisableStrikeVisuals();
            ApplyTelegraphVisuals();

            if (_pillarLight != null)
            {
                if (_pillarLight.transform != transform)
                {
                    _pillarLight.transform.position = new Vector3(groundBasePosition.x, groundBasePosition.y + 1.4f, center.z);
                }

                _pillarLight.color = new Color(1.0f, 0.74f, 0.32f, 1f);
                _pillarLight.intensity = 0.42f;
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
                _telegraphElapsed += dt;
                _telegraphRemaining -= dt;
                if (_telegraphRemaining <= 0f)
                {
                    BeginStrike();
                }
                else
                {
                    ApplyTelegraphVisuals();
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
                    return;
                }

                float t = Mathf.Clamp01(1f - (_activeRemaining / Mathf.Max(0.02f, _activeTotal)));
                if (!_usedVariantB && t >= 0.42f)
                {
                    _usedVariantB = true;
                    BuildJaggedBoltPoints(useVariantB: true);
                    PushBoltGeometryToLines();
                }

                float decay = (1f - t) * (1f - t);
                ApplyStrikeVisuals(decay, t);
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
            _isSecondaryWave = false;
            _usedVariantB = false;
            _telegraphElapsed = 0f;
            _telegraphRemaining = 0f;
            _activeRemaining = 0f;
            _onHitTarget = null;
            _onStrikeBegan = null;
            _hitDedup.Clear();

            if (_strikeCollider != null)
            {
                _strikeCollider.enabled = false;
            }

            if (_pillarLight != null)
            {
                _pillarLight.intensity = 0f;
                _pillarLight.enabled = false;
            }

            DisableTelegraphVisuals();
            DisableStrikeVisuals();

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
            _usedVariantB = false;

            DisableTelegraphVisuals();
            BuildJaggedBoltPoints(useVariantB: false);
            PushBoltGeometryToLines();
            PositionStrikeSprites();
            ApplyStrikeVisuals(1f, 0f);

            if (_strikeCollider != null)
            {
                _strikeCollider.enabled = true;
            }

            if (_vfxSpawner != null && _data != null && _data.Vfx != null && _data.Vfx.LightningSparksVfx != null)
            {
                _vfxSpawner.Play(
                    _data.Vfx.LightningSparksVfx,
                    new Vector3(_groundBasePosition.x, _groundBasePosition.y, transform.position.z));
            }

            _onStrikeBegan?.Invoke(this);
            EvaluateStrikeOverlap();
        }

        private void BuildJaggedBoltPoints(bool useVariantB)
        {
            float baseX = _groundBasePosition.x;
            float baseY = _groundBasePosition.y;
            float z = transform.position.z;
            // Tight cathedral verticality (<= 0.14 * width), strictly grounded at exact _groundBasePosition.y
            float maxJitter = _widthUnits * MaxJitterWidthRatio;
            float[] bias = useVariantB ? StepBiasB : StepBiasA;

            for (int i = 0; i < BoltSegmentCount; i++)
            {
                float t = (float)i / (BoltSegmentCount - 1);
                float y = baseY + _heightUnits * (1f - t);
                float jitter = 0f;
                if (i > 0 && i < BoltSegmentCount - 1)
                {
                    float endTaper = Mathf.Sin(t * Mathf.PI);
                    float rngSample = _rng != null ? _rng.Range(-0.45f, 0.45f) : 0f;
                    float combined = Mathf.Clamp(bias[i] * 0.72f + rngSample * 0.38f, -1f, 1f);
                    jitter = combined * maxJitter * Mathf.Lerp(0.35f, 1f, endTaper);
                }

                _boltPoints[i] = new Vector3(baseX + jitter, y, z);
            }

            // Two short sharp downward fork spurs that never cross below FloorY / platform surface
            BuildForkPoints(_forkLeftPoints, _boltPoints[5], -_widthUnits * 0.62f, -Mathf.Min(2.35f, _heightUnits * 0.22f), baseY + 0.18f, z, useVariantB ? -1f : 1f);
            BuildForkPoints(_forkRightPoints, _boltPoints[9], _widthUnits * 0.56f, -Mathf.Min(2.05f, _heightUnits * 0.20f), baseY + 0.18f, z, useVariantB ? 1f : -1f);
        }

        private static void BuildForkPoints(Vector3[] buffer, Vector3 root, float deltaX, float deltaY, float minY, float z, float jagSign)
        {
            Vector2 start = new Vector2(root.x, root.y);
            Vector2 end = new Vector2(root.x + deltaX, Mathf.Max(minY, root.y + deltaY));
            for (int i = 0; i < buffer.Length; i++)
            {
                float f = (float)i / (buffer.Length - 1);
                float jag = (i == 0 || i == buffer.Length - 1) ? 0f : ((i % 2 == 0 ? 0.14f : -0.12f) * jagSign);
                Vector2 p = Vector2.Lerp(start, end, f);
                buffer[i] = new Vector3(p.x + jag, Mathf.Max(minY, p.y), z);
            }
        }

        private void PushBoltGeometryToLines()
        {
            float halfH = _heightUnits * 0.5f;
            float baseX = _groundBasePosition.x;
            float baseY = _groundBasePosition.y;
            float topY = baseY + _heightUnits;
            float z = transform.position.z;

            // Resurrected StormLightningArc2D bolt: 2-point SkyTop -> FloorY in local space so
            // TransformObjectToWorld(0) carries exact groundBasePosition.x for unique per-pillar world seeds.
            if (_boltLineRenderer != null)
            {
                _boltLineRenderer.useWorldSpace = false;
                _boltLineRenderer.textureMode = LineTextureMode.Stretch;
                _boltLineRenderer.positionCount = 2;
                float boltWidth = _widthUnits * 1.15f;
                _boltLineRenderer.startWidth = boltWidth;
                _boltLineRenderer.endWidth = boltWidth;
                _boltLineRenderer.SetPosition(0, new Vector3(0f, halfH, 0f));
                _boltLineRenderer.SetPosition(1, new Vector3(0f, -halfH, 0f));
            }

            if (_darkBackingBolt != null)
            {
                _darkBackingBolt.useWorldSpace = true;
                _darkBackingBolt.positionCount = 2;
                float backWidth = _widthUnits * 0.62f;
                _darkBackingBolt.startWidth = backWidth;
                _darkBackingBolt.endWidth = backWidth;
                _darkBackingBolt.SetPosition(0, new Vector3(baseX, topY, z));
                _darkBackingBolt.SetPosition(1, new Vector3(baseX, baseY, z));
            }

            if (_outerCoronaBolt != null)
            {
                _outerCoronaBolt.useWorldSpace = true;
                _outerCoronaBolt.positionCount = BoltSegmentCount;
                _outerCoronaBolt.SetPositions(_boltPoints);
            }

            if (_forkLeft != null)
            {
                _forkLeft.useWorldSpace = true;
                _forkLeft.positionCount = ForkSegmentCount;
                _forkLeft.SetPositions(_forkLeftPoints);
            }

            if (_forkRight != null)
            {
                _forkRight.useWorldSpace = true;
                _forkRight.positionCount = ForkSegmentCount;
                _forkRight.SetPositions(_forkRightPoints);
            }
        }

        private void PositionStrikeSprites()
        {
            float baseX = _groundBasePosition.x;
            float baseY = _groundBasePosition.y;
            float z = transform.position.z;

            if (_volumetricColumn != null)
            {
                _volumetricColumn.transform.position = new Vector3(baseX, baseY + _heightUnits * 0.5f, z);
                _volumetricColumn.transform.localScale = new Vector3(_widthUnits * 1.12f, _heightUnits, 1f);
            }

            if (_groundAnchorGlow != null)
            {
                _groundAnchorGlow.transform.position = new Vector3(baseX, baseY + 0.08f, z);
            }

            if (_groundContactRing != null)
            {
                _groundContactRing.transform.position = new Vector3(baseX, baseY + 0.08f, z);
            }

            if (_pillarLight != null && _pillarLight.transform != transform)
            {
                _pillarLight.transform.position = new Vector3(baseX, baseY + 1.55f, z);
            }
        }

        private void ApplyTelegraphVisuals()
        {
            float baseX = _groundBasePosition.x;
            float baseY = _groundBasePosition.y;
            float topY = baseY + _heightUnits;
            float z = transform.position.z;

            float progress = Mathf.Clamp01(_telegraphElapsed / Mathf.Max(0.01f, _telegraphTotal));
            // Strictly <= 2.0 Hz smooth breathing (WCAG 2.3.1 <= 3.0 Hz)
            float pulse = 0.80f + 0.20f * Mathf.Sin(_telegraphElapsed * (2f * Mathf.PI * MaxTelegraphPulseHz));
            float ramp = Mathf.Lerp(0.58f, 1.0f, progress) * pulse;
            float glare = Mathf.Lerp(0.55f, 1.0f, Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale));

            // Stage 2B Wave B: muted ghost pre-weave style (35% alpha) locking into crimson-gold in final 0.38s
            float waveBlend = 0f;
            float ghostAlphaScale = 1f;
            if (_isSecondaryWave)
            {
                waveBlend = _telegraphRemaining > 0.38f ? 1f : Mathf.Clamp01(_telegraphRemaining / 0.38f);
                ghostAlphaScale = Mathf.Lerp(1f, SecondaryWaveGhostAlpha, waveBlend);
            }

            Color spineTop = Color.Lerp(WaveASpineTop, WaveBSpineTop, waveBlend);
            Color spineBot = Color.Lerp(WaveASpineBottom, WaveBSpineBottom, waveBlend);
            Color edgeTop = Color.Lerp(WaveAEdgeTop, WaveBEdgeTop, waveBlend);
            Color edgeBot = Color.Lerp(WaveAEdgeBottom, WaveBEdgeBottom, waveBlend);
            Color floorCol = Color.Lerp(WaveAFloorColor, WaveBFloorColor, waveBlend);

            float alphaGain = ramp * glare * ghostAlphaScale;
            spineTop.a *= alphaGain;
            spineBot.a *= alphaGain;
            edgeTop.a *= alphaGain;
            edgeBot.a *= alphaGain;
            floorCol.a *= alphaGain;

            float halfEdge = _widthUnits * Mathf.Lerp(0.50f, 0.46f, progress);

            if (_telegraphRenderer != null)
            {
                _telegraphRenderer.useWorldSpace = true;
                _telegraphRenderer.positionCount = 2;
                _telegraphRenderer.widthMultiplier = Mathf.Lerp(0.75f, 1.15f, progress);
                _telegraphRenderer.startColor = spineTop;
                _telegraphRenderer.endColor = spineBot;
                _telegraphRenderer.SetPosition(0, new Vector3(baseX, topY, z));
                _telegraphRenderer.SetPosition(1, new Vector3(baseX, baseY + 0.04f, z));
                _telegraphRenderer.enabled = true;
            }

            ApplyTelegraphEdge(_telegraphEdgeLeft, baseX - halfEdge, topY, baseY + 0.04f, z, progress, edgeTop, edgeBot);
            ApplyTelegraphEdge(_telegraphEdgeRight, baseX + halfEdge, topY, baseY + 0.04f, z, progress, edgeTop, edgeBot);

            if (_telegraphFloorBar != null)
            {
                _telegraphFloorBar.useWorldSpace = true;
                _telegraphFloorBar.positionCount = 2;
                _telegraphFloorBar.widthMultiplier = Mathf.Lerp(0.85f, 1.35f, progress);
                _telegraphFloorBar.startColor = floorCol;
                _telegraphFloorBar.endColor = floorCol;
                _telegraphFloorBar.SetPosition(0, new Vector3(baseX - halfEdge, baseY + 0.06f, z));
                _telegraphFloorBar.SetPosition(1, new Vector3(baseX + halfEdge, baseY + 0.06f, z));
                _telegraphFloorBar.enabled = true;
            }

            if (_groundAnchorGlow != null)
            {
                _groundAnchorGlow.transform.position = new Vector3(baseX, baseY + 0.08f, z);
                float gW = _widthUnits * Mathf.Lerp(1.05f, 1.25f, progress);
                _groundAnchorGlow.transform.localScale = new Vector3(gW, gW * 0.34f, 1f);
                Color gCol = floorCol;
                gCol.a = Mathf.Min(0.32f, floorCol.a * 0.36f);
                _groundAnchorGlow.color = gCol;
                _groundAnchorGlow.enabled = true;
            }

            if (_groundContactRing != null)
            {
                _groundContactRing.transform.position = new Vector3(baseX, baseY + 0.10f, z);
                float rW = _widthUnits * Mathf.Lerp(1.16f, 0.94f, progress);
                ApplySpriteScale(_groundContactRing, rW, rW * 0.42f);
                Color rCol = edgeBot;
                rCol.a = Mathf.Min(0.90f, rCol.a);
                _groundContactRing.color = rCol;
                _groundContactRing.enabled = true;
            }

            if (_zenithChevron != null)
            {
                float chevronY = Mathf.Min(topY - 0.6f, baseY + 7.2f);
                float bob = Mathf.Sin(_telegraphElapsed * (2f * Mathf.PI * MaxTelegraphPulseHz)) * 0.16f;
                _zenithChevron.transform.position = new Vector3(baseX, chevronY + bob, z);
                float cSize = _widthUnits * Mathf.Lerp(0.62f, 0.50f, progress);
                ApplySpriteScale(_zenithChevron, cSize, cSize);
                Color cCol = edgeBot;
                cCol.a = Mathf.Clamp01(0.92f * alphaGain);
                _zenithChevron.color = cCol;
                _zenithChevron.enabled = true;
            }

            if (_pillarLight != null)
            {
                _pillarLight.color = Color.Lerp(new Color(1.0f, 0.74f, 0.34f, 1f), new Color(0.78f, 0.52f, 1.0f, 1f), waveBlend);
                _pillarLight.intensity = Mathf.Lerp(0.55f, 0.96f, progress) * pulse * glare * ghostAlphaScale;
                _pillarLight.enabled = true;
            }
        }

        private static void ApplyTelegraphEdge(LineRenderer lr, float x, float topY, float baseY, float z, float progress, Color topCol, Color botCol)
        {
            if (lr == null) return;
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.widthMultiplier = Mathf.Lerp(0.85f, 1.25f, progress);
            lr.startColor = topCol;
            lr.endColor = botCol;
            lr.SetPosition(0, new Vector3(x, topY, z));
            lr.SetPosition(1, new Vector3(x, baseY, z));
            lr.enabled = true;
        }

        private void ApplyStrikeVisuals(float decay01, float normalizedTime)
        {
            float clamped = Mathf.Clamp01(decay01);
            float flashScale = Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale);
            float coreAlpha = clamped * Mathf.Lerp(0.55f, 1.0f, flashScale);
            float glareAlpha = clamped * flashScale;

            if (_boltLineRenderer != null)
            {
                _boltLineRenderer.enabled = coreAlpha > 0.01f;
                _boltLineRenderer.widthMultiplier = Mathf.Lerp(0.42f, 1.0f, clamped);
                Color s = CoreBoltStartColor;
                Color e = CoreBoltEndColor;
                s.a *= coreAlpha;
                e.a *= coreAlpha;
                _boltLineRenderer.startColor = s;
                _boltLineRenderer.endColor = e;
            }

            if (_darkBackingBolt != null)
            {
                _darkBackingBolt.enabled = coreAlpha > 0.01f;
                _darkBackingBolt.widthMultiplier = Mathf.Lerp(0.35f, 1.0f, clamped);
                Color backing = DarkBackingColor;
                backing.a *= coreAlpha;
                _darkBackingBolt.startColor = backing;
                _darkBackingBolt.endColor = backing;
            }

            if (_outerCoronaBolt != null)
            {
                _outerCoronaBolt.enabled = glareAlpha > 0.01f;
                _outerCoronaBolt.widthMultiplier = Mathf.Lerp(0.40f, 1.0f, clamped);
                Color s = OuterCoronaStartColor;
                Color e = OuterCoronaEndColor;
                s.a *= glareAlpha;
                e.a *= glareAlpha;
                _outerCoronaBolt.startColor = s;
                _outerCoronaBolt.endColor = e;
            }

            ApplyForkVisual(_forkLeft, coreAlpha * 0.90f);
            ApplyForkVisual(_forkRight, coreAlpha * 0.86f);

            if (_volumetricColumn != null)
            {
                _volumetricColumn.enabled = glareAlpha > 0.01f;
                Color c = ColumnBaseColor;
                c.a = ColumnBaseColor.a * glareAlpha;
                _volumetricColumn.color = c;
            }

            float ringExpand = 1f - (1f - normalizedTime) * (1f - normalizedTime);
            if (_groundContactRing != null)
            {
                _groundContactRing.enabled = coreAlpha > 0.01f;
                float ringW = _widthUnits * Mathf.Lerp(0.75f, 1.52f, ringExpand);
                ApplySpriteScale(_groundContactRing, ringW, ringW * 0.42f);
                Color c = Color.Lerp(GroundRingStrikeColor, OuterCoronaStartColor, ringExpand * 0.65f);
                c.a = GroundRingStrikeColor.a * coreAlpha;
                _groundContactRing.color = c;
            }

            if (_groundAnchorGlow != null)
            {
                _groundAnchorGlow.enabled = glareAlpha > 0.01f;
                float glowW = _widthUnits * Mathf.Lerp(1.10f, 1.70f, ringExpand);
                ApplySpriteScale(_groundAnchorGlow, glowW, glowW * 0.46f);
                Color c = GroundScorchStrikeColor;
                c.a = GroundScorchStrikeColor.a * glareAlpha;
                _groundAnchorGlow.color = c;
            }

            if (_pillarLight != null)
            {
                _pillarLight.color = new Color(1.0f, 0.82f, 0.44f, 1f);
                _pillarLight.intensity = 1.75f * glareAlpha;
                _pillarLight.enabled = glareAlpha > 0.01f;
            }
        }

        private static void ApplyForkVisual(LineRenderer line, float alpha01)
        {
            if (line == null) return;
            line.enabled = alpha01 > 0.01f;
            line.widthMultiplier = Mathf.Lerp(0.35f, 1.0f, alpha01);
            Color s = ForkStartColor;
            Color e = ForkEndColor;
            s.a *= alpha01;
            line.startColor = s;
            line.endColor = e;
        }

        private void DisableTelegraphVisuals()
        {
            if (_telegraphRenderer != null) _telegraphRenderer.enabled = false;
            if (_telegraphEdgeLeft != null) _telegraphEdgeLeft.enabled = false;
            if (_telegraphEdgeRight != null) _telegraphEdgeRight.enabled = false;
            if (_telegraphFloorBar != null) _telegraphFloorBar.enabled = false;
            if (_zenithChevron != null) _zenithChevron.enabled = false;
            if (!_isStriking)
            {
                if (_groundAnchorGlow != null) _groundAnchorGlow.enabled = false;
                if (_groundContactRing != null) _groundContactRing.enabled = false;
            }
        }

        private void DisableStrikeVisuals()
        {
            if (_boltLineRenderer != null) _boltLineRenderer.enabled = false;
            if (_darkBackingBolt != null) _darkBackingBolt.enabled = false;
            if (_outerCoronaBolt != null) _outerCoronaBolt.enabled = false;
            if (_forkLeft != null) _forkLeft.enabled = false;
            if (_forkRight != null) _forkRight.enabled = false;
            if (_volumetricColumn != null) _volumetricColumn.enabled = false;
            if (!_isTelegraphing)
            {
                if (_groundAnchorGlow != null) _groundAnchorGlow.enabled = false;
                if (_groundContactRing != null) _groundContactRing.enabled = false;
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
                    TriggerPlayerHitStop();
                    _onHitTarget?.Invoke(targetHealth, info);
                }
            }
        }

        private void TriggerPlayerHitStop()
        {
            if (_triggerHitStop != null)
            {
                _triggerHitStop(PlayerHitStopSeconds);
                return;
            }

            if (_hitStop != null && !BossUnscaledWait.IsMenuPaused(_hitStop))
            {
                _hitStop.Trigger(PlayerHitStopSeconds);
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

            EnsureVisualRig();
        }

        private void EnsureVisualRig()
        {
            if (_visualRigBuilt)
            {
                return;
            }

            _visualRigBuilt = true;
            int sortingLayerId = _boltLineRenderer != null ? _boltLineRenderer.sortingLayerID : SortingLayer.NameToID("VFX");
            Material mat = _sharedAdditiveMaterial != null
                ? _sharedAdditiveMaterial
                : (_boltLineRenderer != null ? _boltLineRenderer.sharedMaterial : null);

            ConfigureExistingLine(_telegraphRenderer, 0.11f, 0.14f, sortingLayerId, 14);
            ConfigureExistingLine(_boltLineRenderer, 0.28f, 0.18f, sortingLayerId, 18);

            _telegraphEdgeLeft = CreateChildLine("TelegraphEdgeLeft", mat, sortingLayerId, 14, 0.14f, 0.14f, 2);
            _telegraphEdgeRight = CreateChildLine("TelegraphEdgeRight", mat, sortingLayerId, 14, 0.14f, 0.14f, 2);
            _telegraphFloorBar = CreateChildLine("TelegraphFloorBar", mat, sortingLayerId, 15, 0.12f, 0.12f, 2);
            _darkBackingBolt = CreateChildLine("DarkBackingBolt", mat, sortingLayerId, 15, _widthUnits * 0.62f, _widthUnits * 0.62f, 2);
            _outerCoronaBolt = CreateChildLine("OuterCoronaBolt", mat, sortingLayerId, 16, 0.96f, 0.72f, BoltSegmentCount);
            _forkLeft = CreateChildLine("ForkLeft", mat, sortingLayerId, 17, 0.14f, 0.025f, ForkSegmentCount);
            _forkRight = CreateChildLine("ForkRight", mat, sortingLayerId, 17, 0.14f, 0.025f, ForkSegmentCount);

            Sprite starburst = _starburstSprite != null ? _starburstSprite : Phase2VfxProceduralSprites.SoftRing;
            Sprite chevron = _chevronSprite != null ? _chevronSprite : Phase2VfxProceduralSprites.SoftGlow;
            _volumetricColumn = CreateChildSprite("VolumetricColumn", Phase2VfxProceduralSprites.SoftColumn, mat, sortingLayerId, 13);
            _groundAnchorGlow = CreateChildSprite("GroundAnchorGlow", Phase2VfxProceduralSprites.SoftGlow, mat, sortingLayerId, 15);
            _groundContactRing = CreateChildSprite("GroundContactRing", starburst, mat, sortingLayerId, 19);
            _zenithChevron = CreateChildSprite("ZenithChevron", chevron, mat, sortingLayerId, 19);

            ApplySharedMaterialToRig();
        }

        private void ApplySharedMaterialToRig()
        {
            Material addMat = _sharedAdditiveMaterial;
            Material arcMat = _lightningArcMaterial != null
                ? _lightningArcMaterial
                : (_boltLineRenderer != null && _boltLineRenderer.sharedMaterial != null
                    ? _boltLineRenderer.sharedMaterial
                    : addMat);
            Material backingMat = _darkBackingMaterial != null ? _darkBackingMaterial : addMat;
            Material railMat = _dashedRailMaterial != null ? _dashedRailMaterial : addMat;
            Material alphaMat = _fxAlphaMaterial != null ? _fxAlphaMaterial : addMat;

            // Resurrect StormLightningArc2D on _boltLineRenderer (NEVER overwrite with EmissiveHdr2D!).
            if (_boltLineRenderer != null)
            {
                if (arcMat != null) _boltLineRenderer.sharedMaterial = arcMat;
                _boltLineRenderer.textureMode = LineTextureMode.Stretch;
                _boltLineRenderer.sortingOrder = 18;
            }

            if (_darkBackingBolt != null)
            {
                if (backingMat != null) _darkBackingBolt.sharedMaterial = backingMat;
                _darkBackingBolt.sortingOrder = 15;
            }

            if (_telegraphEdgeLeft != null)
            {
                if (railMat != null) _telegraphEdgeLeft.sharedMaterial = railMat;
                _telegraphEdgeLeft.textureMode = _dashedRailMaterial != null ? LineTextureMode.Tile : LineTextureMode.Stretch;
            }

            if (_telegraphEdgeRight != null)
            {
                if (railMat != null) _telegraphEdgeRight.sharedMaterial = railMat;
                _telegraphEdgeRight.textureMode = _dashedRailMaterial != null ? LineTextureMode.Tile : LineTextureMode.Stretch;
            }

            if (_telegraphRenderer != null && addMat != null) _telegraphRenderer.sharedMaterial = addMat;
            if (_telegraphFloorBar != null && addMat != null) _telegraphFloorBar.sharedMaterial = addMat;
            if (_outerCoronaBolt != null && addMat != null) _outerCoronaBolt.sharedMaterial = addMat;
            if (_forkLeft != null && addMat != null) _forkLeft.sharedMaterial = addMat;
            if (_forkRight != null && addMat != null) _forkRight.sharedMaterial = addMat;
            if (_volumetricColumn != null && addMat != null) _volumetricColumn.sharedMaterial = addMat;
            if (_groundAnchorGlow != null && addMat != null) _groundAnchorGlow.sharedMaterial = addMat;

            if (_groundContactRing != null)
            {
                if (_starburstSprite != null) _groundContactRing.sprite = _starburstSprite;
                if (alphaMat != null) _groundContactRing.sharedMaterial = alphaMat;
            }

            if (_zenithChevron != null)
            {
                if (_chevronSprite != null) _zenithChevron.sprite = _chevronSprite;
                if (alphaMat != null) _zenithChevron.sharedMaterial = alphaMat;
            }
        }

        private static void ApplySpriteScale(SpriteRenderer sr, float targetWidth, float targetHeight)
        {
            if (sr == null) return;
            Sprite sprite = sr.sprite;
            float sw = sprite != null ? sprite.bounds.size.x : 1f;
            float sh = sprite != null ? sprite.bounds.size.y : 1f;
            float sx = sw > 1e-4f ? targetWidth / sw : targetWidth;
            float sy = sh > 1e-4f ? targetHeight / sh : targetHeight;
            sr.transform.localScale = new Vector3(sx, sy, 1f);
        }

        private static void ConfigureExistingLine(LineRenderer lr, float startWidth, float endWidth, int sortingLayerId, int order)
        {
            if (lr == null) return;
            lr.useWorldSpace = true;
            lr.sortingLayerID = sortingLayerId;
            lr.sortingOrder = order;
            lr.startWidth = startWidth;
            lr.endWidth = endWidth;
            lr.numCapVertices = 3;
            lr.numCornerVertices = 2;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
        }

        private LineRenderer CreateChildLine(string name, Material mat, int sortingLayerId, int order, float startWidth, float endWidth, int pointCount)
        {
            var go = new GameObject(name) { layer = gameObject.layer };
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            if (mat != null) lr.sharedMaterial = mat;
            lr.sortingLayerID = sortingLayerId;
            lr.sortingOrder = order;
            lr.useWorldSpace = true;
            lr.startWidth = startWidth;
            lr.endWidth = endWidth;
            lr.numCapVertices = 3;
            lr.numCornerVertices = 2;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.positionCount = pointCount;
            lr.enabled = false;
            return lr;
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
    }
}
