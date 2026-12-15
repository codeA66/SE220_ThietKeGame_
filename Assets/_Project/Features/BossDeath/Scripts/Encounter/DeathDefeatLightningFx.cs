using DeadCells.Combat;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// World-space cathedral sky-vortex lightning strike for DeathDefeatState Beat 7 (Death.hx:2482-2490).
    /// Renders a jagged HDR cyan-white main bolt, two secondary fork branches, a vertical volumetric
    /// light column, an expanding disintegration halo, and a dynamic Point Light2D illuminating the arena
    /// with TEaseIn quadratic decay strictly on unscaled time. Zero per-frame allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DeathDefeatLightningFx : MonoBehaviour
    {
        public const float DefaultStrikeDurationSeconds = 0.95f;
        private const int MainBoltPointCount = 12;
        private const int BranchPointCount = 6;
        private const float SkyTopExtraHeightUnits = 5.5f;
        private const float DefaultLightPeakIntensity = 3.2f;
        private const float BeamBaseWidthUnits = 1.35f;
        private const float ImpactHaloStartScale = 0.28f;
        private const float ImpactHaloEndScale = 0.55f;
        private const float PixelGridPpu = 32f;

        private static readonly Color CoreBoltStartColor = Color.white;                                  // #FFFFFF razor core
        private static readonly Color CoreBoltEndColor = new Color32(224, 248, 255, 255);                // #E0F8FF
        private static readonly Color OuterCoronaStartColor = new Color32(123, 30, 255, 212);            // #7B1EFF crisp corona
        private static readonly Color OuterCoronaEndColor = new Color32(123, 30, 255, 92);               // #7B1EFF
        private static readonly Color BranchStartColor = new Color32(220, 245, 255, 242);
        private static readonly Color BranchEndColor = new Color32(123, 30, 255, 0);
        private static readonly Color BeamBaseColor = new Color32(123, 30, 255, 61);                     // alpha <= 0.24
        private static readonly Color ImpactHaloBaseColor = new Color32(180, 145, 255, 82);              // alpha <= 0.32

        // 12-point pixel-stepped staircase zig-zag profile: paired horizontal ledges & crisp vertical drops
        private static readonly float[] StaircaseFractions = { 0.00f, 0.16f, 0.16f, 0.36f, 0.36f, 0.56f, 0.56f, 0.74f, 0.74f, 0.88f, 0.88f, 1.00f };
        private static readonly float[] PrimaryOffsetsA = { 0f, -0.44f, 0.38f, 0.38f, -0.56f, -0.56f, 0.47f, 0.47f, -0.31f, -0.31f, 0.16f, 0f };
        private static readonly float[] PrimaryOffsetsB = { 0f, 0.34f, -0.47f, -0.47f, 0.53f, 0.53f, -0.41f, -0.41f, 0.28f, 0.28f, -0.12f, 0f };

        [Header("Procedural Bolt Renderers")]
        [SerializeField] private LineRenderer _primaryBolt;
        [SerializeField] private LineRenderer _outerGlowBolt;
        [SerializeField] private LineRenderer _branchLeft;
        [SerializeField] private LineRenderer _branchRight;

        [Header("Volumetric Glow & Dynamic Sky Flash Light")]
        [SerializeField] private SpriteRenderer _beamGlow;
        [SerializeField] private SpriteRenderer _impactHalo;
        [SerializeField] private Light2D _strikeLight;
        [SerializeField, Min(0.5f)] private float _lightPeakIntensity = DefaultLightPeakIntensity;

        [Header("Pause Guard")]
        [SerializeField] private HitStop _hitStop;

        private readonly Vector3[] _mainPoints = new Vector3[MainBoltPointCount];
        private readonly Vector3[] _branchLeftPoints = new Vector3[BranchPointCount];
        private readonly Vector3[] _branchRightPoints = new Vector3[BranchPointCount];

        private float _elapsed;
        private float _duration;
        private bool _active;
        private bool _usedVariantB;
        private Vector2 _skyOrigin;
        private Vector2 _impactTarget;

        public bool IsActive => _active;
        public float CurrentIntensity { get; private set; }
        public Vector2 LastStrikeOrigin => _skyOrigin;
        public Vector2 LastStrikeTarget => _impactTarget;
        public LineRenderer PrimaryBolt => _primaryBolt;
        public LineRenderer OuterGlowBolt => _outerGlowBolt;
        public LineRenderer BranchLeft => _branchLeft;
        public LineRenderer BranchRight => _branchRight;
        public SpriteRenderer BeamGlow => _beamGlow;
        public SpriteRenderer ImpactHalo => _impactHalo;
        public Light2D StrikeLight => _strikeLight;

        private void Awake()
        {
            if (_hitStop == null)
            {
                _hitStop = FindAnyObjectByType<HitStop>();
            }

            ClearImmediate();
        }

        private void Update()
        {
            if (_active)
            {
                TickUnscaled(Time.unscaledDeltaTime);
            }
        }

        private void OnDisable()
        {
            ClearImmediate();
        }

        public void Configure(
            LineRenderer primaryBolt,
            LineRenderer branchLeft,
            LineRenderer branchRight,
            SpriteRenderer beamGlow,
            SpriteRenderer impactHalo,
            Light2D strikeLight,
            HitStop hitStop = null,
            float lightPeakIntensity = DefaultLightPeakIntensity,
            LineRenderer outerGlowBolt = null)
        {
            _primaryBolt = primaryBolt;
            _outerGlowBolt = outerGlowBolt;
            _branchLeft = branchLeft;
            _branchRight = branchRight;
            _beamGlow = beamGlow;
            _impactHalo = impactHalo;
            _strikeLight = strikeLight;
            _hitStop = hitStop;
            _lightPeakIntensity = Mathf.Max(0.5f, lightPeakIntensity);
            ClearImmediate();
        }

        public void PlayStrike(Vector2 bossCenter, Vector2 lightningSkyPos, float durationSeconds = DefaultStrikeDurationSeconds)
        {
            float topY = Mathf.Max(lightningSkyPos.y + SkyTopExtraHeightUnits, bossCenter.y + 10.0f);
            _skyOrigin = new Vector2(lightningSkyPos.x, topY);
            _impactTarget = bossCenter;
            _duration = Mathf.Max(0.15f, durationSeconds);
            _elapsed = 0f;
            _active = true;
            _usedVariantB = false;

            BuildBoltGeometry(useVariantB: false);
            PositionBeamAndImpact();
            ApplyIntensity(1f, normalizedTime: 0f);
        }

        public void TickUnscaled(float rawUnscaledDt)
        {
            if (!_active)
            {
                return;
            }

            float nextElapsed = BossUnscaledWait.AccumulateUnscaledDelta(_elapsed, rawUnscaledDt, _hitStop);
            if (Mathf.Approximately(nextElapsed, _elapsed))
            {
                return;
            }

            _elapsed = nextElapsed;
            float t = Mathf.Clamp01(_elapsed / _duration);

            // Single gentle mid-strike jagged fork shift (~0.35s in -> strictly <= 2.5 Hz photosafe)
            if (!_usedVariantB && t >= 0.36f)
            {
                _usedVariantB = true;
                BuildBoltGeometry(useVariantB: true);
            }

            if (t >= 1f)
            {
                ClearImmediate();
                return;
            }

            // Death.hx:2488 TEaseIn decay from 1.0 -> 0.0
            float easeDecay = (1f - t) * (1f - t);
            ApplyIntensity(easeDecay, t);
        }

        public void ClearImmediate()
        {
            _active = false;
            _elapsed = 0f;
            _duration = 0f;
            CurrentIntensity = 0f;

            if (_primaryBolt != null)
            {
                _primaryBolt.enabled = false;
            }

            if (_outerGlowBolt != null)
            {
                _outerGlowBolt.enabled = false;
            }

            if (_branchLeft != null)
            {
                _branchLeft.enabled = false;
            }

            if (_branchRight != null)
            {
                _branchRight.enabled = false;
            }

            if (_beamGlow != null)
            {
                _beamGlow.enabled = false;
            }

            if (_impactHalo != null)
            {
                _impactHalo.enabled = false;
            }

            if (_strikeLight != null)
            {
                _strikeLight.intensity = 0f;
                _strikeLight.enabled = false;
            }
        }

        private void BuildBoltGeometry(bool useVariantB)
        {
            float[] offsets = useVariantB ? PrimaryOffsetsB : PrimaryOffsetsA;
            float baseX = _impactTarget.x;

            for (int i = 0; i < MainBoltPointCount; i++)
            {
                float frac = StaircaseFractions[i];
                float worldY = Mathf.Lerp(_skyOrigin.y, _impactTarget.y, frac);
                float driftX = Mathf.Lerp(_skyOrigin.x, baseX, frac) + offsets[i];
                Vector2 p = SnapToPixelGrid(new Vector2(driftX, worldY));
                _mainPoints[i] = new Vector3(p.x, p.y, 0f);
            }

            ApplyLinePoints(_primaryBolt, _mainPoints);
            ApplyLinePoints(_outerGlowBolt, _mainPoints);

            // Left fork splits from index 3 downward-left in crisp pixel staircase jogs
            Vector2 leftRoot = _mainPoints[3];
            float sign = useVariantB ? -1f : 1f;
            BuildSteppedBranch(leftRoot, new Vector2(-2.35f, -3.50f), sign, _branchLeftPoints);
            ApplyLinePoints(_branchLeft, _branchLeftPoints);

            // Right fork splits from index 5 downward-right in crisp pixel staircase jogs
            Vector2 rightRoot = _mainPoints[5];
            BuildSteppedBranch(rightRoot, new Vector2(2.25f, -3.15f), -sign, _branchRightPoints);
            ApplyLinePoints(_branchRight, _branchRightPoints);
        }

        private static void BuildSteppedBranch(Vector2 root, Vector2 delta, float jagSign, Vector3[] buffer)
        {
            Vector2 p0 = SnapToPixelGrid(root);
            Vector2 p1 = SnapToPixelGrid(new Vector2(root.x + delta.x * 0.32f, root.y + delta.y * 0.14f));
            Vector2 p2 = SnapToPixelGrid(new Vector2(p1.x, root.y + delta.y * 0.46f));
            Vector2 p3 = SnapToPixelGrid(new Vector2(root.x + delta.x * 0.72f + jagSign * 0.18f, p2.y));
            Vector2 p4 = SnapToPixelGrid(new Vector2(p3.x, root.y + delta.y * 0.80f));
            Vector2 p5 = SnapToPixelGrid(root + delta);

            buffer[0] = new Vector3(p0.x, p0.y, 0f);
            buffer[1] = new Vector3(p1.x, p1.y, 0f);
            buffer[2] = new Vector3(p2.x, p2.y, 0f);
            buffer[3] = new Vector3(p3.x, p3.y, 0f);
            buffer[4] = new Vector3(p4.x, p4.y, 0f);
            buffer[5] = new Vector3(p5.x, p5.y, 0f);
        }

        private void PositionBeamAndImpact()
        {
            Vector2 mid = (_skyOrigin + _impactTarget) * 0.5f;
            Vector2 delta = _impactTarget - _skyOrigin;
            float dist = Mathf.Max(2f, delta.magnitude);
            float angleDeg = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg + 90f;

            if (_beamGlow != null)
            {
                Transform t = _beamGlow.transform;
                t.position = new Vector3(mid.x, mid.y, 0f);
                t.rotation = Quaternion.Euler(0f, 0f, angleDeg);
                Vector2 spriteSize = _beamGlow.sprite != null ? (Vector2)_beamGlow.sprite.bounds.size : Vector2.one;
                float scaleX = (BeamBaseWidthUnits * 1.35f) / Mathf.Max(0.05f, spriteSize.x);
                float scaleY = (dist * 1.25f) / Mathf.Max(0.05f, spriteSize.y);
                t.localScale = new Vector3(scaleX, scaleY, 1f);
            }

            if (_impactHalo != null)
            {
                _impactHalo.transform.position = new Vector3(_impactTarget.x, _impactTarget.y, 0f);
            }

            if (_strikeLight != null)
            {
                _strikeLight.transform.position = new Vector3(
                    Mathf.Lerp(_impactTarget.x, _skyOrigin.x, 0.25f),
                    _impactTarget.y + 1.8f,
                    0f);
            }
        }

        private void ApplyIntensity(float intensity01, float normalizedTime)
        {
            float clamped = Mathf.Clamp01(intensity01);
            float flashScale = Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale);
            float coreIntensity = clamped * Mathf.Lerp(0.45f, 1f, flashScale);
            float glareIntensity = clamped * flashScale;
            CurrentIntensity = clamped;

            if (_primaryBolt != null)
            {
                _primaryBolt.enabled = clamped > 0.01f;
                _primaryBolt.numCornerVertices = 0;
                _primaryBolt.numCapVertices = 0;
                _primaryBolt.widthMultiplier = Mathf.Lerp(0.10f, 0.20f, clamped);
                Color s = CoreBoltStartColor;
                Color e = CoreBoltEndColor;
                s.a *= coreIntensity;
                e.a *= coreIntensity;
                _primaryBolt.startColor = s;
                _primaryBolt.endColor = e;
            }

            if (_outerGlowBolt != null)
            {
                _outerGlowBolt.enabled = glareIntensity > 0.01f;
                _outerGlowBolt.numCornerVertices = 0;
                _outerGlowBolt.numCapVertices = 0;
                _outerGlowBolt.widthMultiplier = Mathf.Lerp(0.26f, 0.46f, clamped);
                Color s = OuterCoronaStartColor;
                Color e = OuterCoronaEndColor;
                s.a *= glareIntensity;
                e.a *= glareIntensity;
                _outerGlowBolt.startColor = s;
                _outerGlowBolt.endColor = e;
            }

            ApplyBranchVisual(_branchLeft, coreIntensity * 0.90f);
            ApplyBranchVisual(_branchRight, coreIntensity * 0.86f);

            if (_beamGlow != null)
            {
                _beamGlow.enabled = glareIntensity > 0.01f;
                Color c = BeamBaseColor;
                c.a = Mathf.Min(0.24f, BeamBaseColor.a * glareIntensity);
                _beamGlow.color = c;
            }

            if (_impactHalo != null)
            {
                _impactHalo.enabled = glareIntensity > 0.01f;
                float scale = Mathf.Lerp(ImpactHaloStartScale, ImpactHaloEndScale, 1f - Mathf.Pow(1f - normalizedTime, 2f));
                _impactHalo.transform.localScale = new Vector3(scale, scale, 1f);
                Color c = ImpactHaloBaseColor;
                c.a = Mathf.Min(0.32f, ImpactHaloBaseColor.a * glareIntensity);
                _impactHalo.color = c;
            }

            if (_strikeLight != null)
            {
                _strikeLight.enabled = glareIntensity > 0.01f;
                _strikeLight.intensity = _lightPeakIntensity * glareIntensity;
            }
        }

        private static void ApplyBranchVisual(LineRenderer line, float alpha01)
        {
            if (line == null)
            {
                return;
            }

            line.enabled = alpha01 > 0.01f;
            line.numCornerVertices = 0;
            line.numCapVertices = 0;
            line.widthMultiplier = Mathf.Lerp(0.05f, 0.14f, alpha01);
            Color s = BranchStartColor;
            Color e = BranchEndColor;
            s.a *= alpha01;
            line.startColor = s;
            line.endColor = e;
        }

        private static Vector2 SnapToPixelGrid(Vector2 p)
        {
            return new Vector2(
                Mathf.Round(p.x * PixelGridPpu) / PixelGridPpu,
                Mathf.Round(p.y * PixelGridPpu) / PixelGridPpu);
        }

        private static void ApplyLinePoints(LineRenderer line, Vector3[] points)
        {
            if (line == null || points == null)
            {
                return;
            }

            line.useWorldSpace = true;
            line.positionCount = points.Length;
            line.SetPositions(points);
        }
    }
}
