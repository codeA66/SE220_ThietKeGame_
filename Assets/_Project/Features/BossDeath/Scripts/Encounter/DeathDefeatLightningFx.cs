using DeadCells.Combat;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DeadCells.BossDeath
{
    public enum DeathLightningPalette
    {
        Phase1SpectralCyan = 0,
        Phase2CrimsonGoldEclipse = 1
    }

    /// <summary>
    /// World-space cathedral sky-vortex lightning strike for DeathDefeatState Beat 7 (Death.hx:2482-2490)
    /// and Phase 2 Awakening Sequence E Beat E4 (Crimson-Gold Eclipse palette).
    /// Renders a jagged HDR main bolt, two secondary fork branches, a vertical volumetric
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
        private const float BeamBaseWidthUnits = 3.2f;
        private const float ImpactHaloStartScale = 0.45f;
        private const float ImpactHaloEndScale = 1.95f;

        // Phase 1 Spectral Cyan palette (default — 100% preserved)
        private static readonly Color CoreBoltStartColor = new Color(0.95f, 1.00f, 1.00f, 1f);
        private static readonly Color CoreBoltEndColor = new Color(0.55f, 0.96f, 1.00f, 1f);
        private static readonly Color OuterCoronaStartColor = new Color(0.35f, 0.90f, 1.00f, 0.34f);
        private static readonly Color OuterCoronaEndColor = new Color(0.55f, 0.42f, 1.00f, 0.16f);
        private static readonly Color BranchStartColor = new Color(0.45f, 0.95f, 1.00f, 0.92f);
        private static readonly Color BranchEndColor = new Color(0.62f, 0.47f, 1.00f, 0.0f);
        private static readonly Color BeamBaseColor = new Color(0.42f, 0.88f, 1.00f, 0.34f);
        private static readonly Color ImpactHaloBaseColor = new Color(0.72f, 0.96f, 1.00f, 0.72f);
        private static readonly Color Phase1StrikeLightDefaultColor = new Color32(156, 246, 255, 255); // #9CF6FF

        // Phase 2 Crimson-Gold Eclipse palette (#FFF6D6 core, #D9A74A/#D12F3F corona & forks)
        private static readonly Color Phase2CoreBoltStartColor = new Color32(255, 246, 214, 255);      // #FFF6D6
        private static readonly Color Phase2CoreBoltEndColor = new Color32(255, 209, 102, 255);        // #FFD166
        private static readonly Color Phase2OuterCoronaStartColor = new Color(0.851f, 0.655f, 0.290f, 0.42f); // #D9A74A
        private static readonly Color Phase2OuterCoronaEndColor = new Color(0.820f, 0.184f, 0.247f, 0.24f);   // #D12F3F
        private static readonly Color Phase2BranchStartColor = new Color(0.851f, 0.655f, 0.290f, 0.94f);      // #D9A74A
        private static readonly Color Phase2BranchEndColor = new Color(0.820f, 0.184f, 0.247f, 0.0f);         // #D12F3F
        private static readonly Color Phase2BeamBaseColor = new Color(0.86f, 0.44f, 0.24f, 0.36f);
        private static readonly Color Phase2ImpactHaloBaseColor = new Color(0.96f, 0.68f, 0.28f, 0.78f);
        private static readonly Color Phase2StrikeLightColor = new Color32(255, 212, 122, 255);        // #FFD47A

        private static readonly float[] PrimaryOffsetsA = { 0f, -0.52f, 0.44f, -0.78f, 0.56f, -0.36f, 0.68f, -0.48f, 0.34f, -0.26f, 0.14f, 0f };
        private static readonly float[] PrimaryOffsetsB = { 0f, -0.34f, 0.62f, -0.46f, 0.74f, -0.58f, 0.38f, -0.62f, 0.42f, -0.18f, 0.08f, 0f };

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
        private DeathLightningPalette _activePalette = DeathLightningPalette.Phase1SpectralCyan;
        private Color _cachedPhase1LightColor = Phase1StrikeLightDefaultColor;
        private bool _hasCachedPhase1LightColor;

        public bool IsActive => _active;
        public float CurrentIntensity { get; private set; }
        public Vector2 LastStrikeOrigin => _skyOrigin;
        public Vector2 LastStrikeTarget => _impactTarget;
        public DeathLightningPalette ActivePalette => _activePalette;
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

            CachePhase1LightColor();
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
            _hasCachedPhase1LightColor = false;
            CachePhase1LightColor();
            ClearImmediate();
        }

        public void PlayStrike(Vector2 bossCenter, Vector2 lightningSkyPos, float durationSeconds = DefaultStrikeDurationSeconds)
        {
            PlayStrike(bossCenter, lightningSkyPos, durationSeconds, DeathLightningPalette.Phase1SpectralCyan);
        }

        public void PlayStrike(
            Vector2 bossCenter,
            Vector2 lightningSkyPos,
            float durationSeconds,
            DeathLightningPalette palette)
        {
            CachePhase1LightColor();
            _activePalette = palette;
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
                if (_hasCachedPhase1LightColor)
                {
                    _strikeLight.color = _cachedPhase1LightColor;
                }
                _strikeLight.enabled = false;
            }
        }

        private void BuildBoltGeometry(bool useVariantB)
        {
            float[] offsets = useVariantB ? PrimaryOffsetsB : PrimaryOffsetsA;
            Vector2 delta = _impactTarget - _skyOrigin;
            float length = Mathf.Max(0.1f, delta.magnitude);
            Vector2 dir = delta / length;
            Vector2 perp = new Vector2(-dir.y, dir.x);

            for (int i = 0; i < MainBoltPointCount; i++)
            {
                float frac = i / (float)(MainBoltPointCount - 1);
                Vector2 p = Vector2.Lerp(_skyOrigin, _impactTarget, frac) + perp * offsets[i];
                _mainPoints[i] = new Vector3(p.x, p.y, 0f);
            }

            ApplyLinePoints(_primaryBolt, _mainPoints);
            ApplyLinePoints(_outerGlowBolt, _mainPoints);

            // Left fork splits from index 3 downward-left
            Vector2 leftRoot = _mainPoints[3];
            Vector2 leftEnd = leftRoot + new Vector2(-2.75f, -4.10f);
            for (int i = 0; i < BranchPointCount; i++)
            {
                float frac = i / (float)(BranchPointCount - 1);
                float jag = (i == 0 || i == BranchPointCount - 1) ? 0f : ((i % 2 == 0 ? 0.34f : -0.32f) * (useVariantB ? -1f : 1f));
                Vector2 p = Vector2.Lerp(leftRoot, leftEnd, frac) + new Vector2(jag, 0f);
                _branchLeftPoints[i] = new Vector3(p.x, p.y, 0f);
            }

            ApplyLinePoints(_branchLeft, _branchLeftPoints);

            // Right fork splits from index 5 downward-right
            Vector2 rightRoot = _mainPoints[5];
            Vector2 rightEnd = rightRoot + new Vector2(2.60f, -3.65f);
            for (int i = 0; i < BranchPointCount; i++)
            {
                float frac = i / (float)(BranchPointCount - 1);
                float jag = (i == 0 || i == BranchPointCount - 1) ? 0f : ((i % 2 == 0 ? -0.28f : 0.30f) * (useVariantB ? -1f : 1f));
                Vector2 p = Vector2.Lerp(rightRoot, rightEnd, frac) + new Vector2(jag, 0f);
                _branchRightPoints[i] = new Vector3(p.x, p.y, 0f);
            }

            ApplyLinePoints(_branchRight, _branchRightPoints);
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

            bool isPhase2 = _activePalette == DeathLightningPalette.Phase2CrimsonGoldEclipse;
            Color coreStart = isPhase2 ? Phase2CoreBoltStartColor : CoreBoltStartColor;
            Color coreEnd = isPhase2 ? Phase2CoreBoltEndColor : CoreBoltEndColor;
            Color coronaStart = isPhase2 ? Phase2OuterCoronaStartColor : OuterCoronaStartColor;
            Color coronaEnd = isPhase2 ? Phase2OuterCoronaEndColor : OuterCoronaEndColor;
            Color branchStart = isPhase2 ? Phase2BranchStartColor : BranchStartColor;
            Color branchEnd = isPhase2 ? Phase2BranchEndColor : BranchEndColor;
            Color beamBase = isPhase2 ? Phase2BeamBaseColor : BeamBaseColor;
            Color impactHaloBase = isPhase2 ? Phase2ImpactHaloBaseColor : ImpactHaloBaseColor;
            Color lightColor = isPhase2 ? Phase2StrikeLightColor : (_hasCachedPhase1LightColor ? _cachedPhase1LightColor : Phase1StrikeLightDefaultColor);

            if (_primaryBolt != null)
            {
                _primaryBolt.enabled = clamped > 0.01f;
                _primaryBolt.widthMultiplier = Mathf.Lerp(0.08f, 0.34f, clamped);
                Color s = coreStart;
                Color e = coreEnd;
                s.a *= coreIntensity;
                e.a *= coreIntensity;
                _primaryBolt.startColor = s;
                _primaryBolt.endColor = e;
            }

            if (_outerGlowBolt != null)
            {
                _outerGlowBolt.enabled = glareIntensity > 0.01f;
                _outerGlowBolt.widthMultiplier = Mathf.Lerp(0.45f, 1.35f, clamped);
                Color s = coronaStart;
                Color e = coronaEnd;
                s.a *= glareIntensity;
                e.a *= glareIntensity;
                _outerGlowBolt.startColor = s;
                _outerGlowBolt.endColor = e;
            }

            ApplyBranchVisual(_branchLeft, coreIntensity * 0.90f, branchStart, branchEnd);
            ApplyBranchVisual(_branchRight, coreIntensity * 0.85f, branchStart, branchEnd);

            if (_beamGlow != null)
            {
                _beamGlow.enabled = glareIntensity > 0.01f;
                Color c = beamBase;
                c.a = beamBase.a * glareIntensity;
                _beamGlow.color = c;
            }

            if (_impactHalo != null)
            {
                _impactHalo.enabled = glareIntensity > 0.01f;
                float scale = Mathf.Lerp(ImpactHaloStartScale, ImpactHaloEndScale, 1f - Mathf.Pow(1f - normalizedTime, 2f));
                _impactHalo.transform.localScale = new Vector3(scale, scale, 1f);
                Color c = impactHaloBase;
                c.a = impactHaloBase.a * glareIntensity;
                _impactHalo.color = c;
            }

            if (_strikeLight != null)
            {
                _strikeLight.enabled = glareIntensity > 0.01f;
                _strikeLight.color = lightColor;
                _strikeLight.intensity = _lightPeakIntensity * glareIntensity;
            }
        }

        private void CachePhase1LightColor()
        {
            if (!_hasCachedPhase1LightColor && _strikeLight != null)
            {
                _cachedPhase1LightColor = _strikeLight.color;
                _hasCachedPhase1LightColor = true;
            }
        }

        private static void ApplyBranchVisual(LineRenderer line, float alpha01, Color startColor, Color endColor)
        {
            if (line == null)
            {
                return;
            }

            line.enabled = alpha01 > 0.01f;
            line.widthMultiplier = Mathf.Lerp(0.05f, 0.19f, alpha01);
            Color s = startColor;
            Color e = endColor;
            s.a *= alpha01;
            line.startColor = s;
            line.endColor = e;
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
