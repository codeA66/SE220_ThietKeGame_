using DeadCells.Combat;
using DeadCells.Core;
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
        private const float BeamBaseWidthUnits = 1.35f;
        private const float Phase2BeamBaseWidthUnits = 3.2f;
        private const float ImpactHaloStartScale = 0.28f;
        private const float ImpactHaloEndScale = 0.55f;
        private const float Phase2ImpactHaloStartScale = 0.45f;
        private const float Phase2ImpactHaloEndScale = 1.95f;
        private const float PixelGridPpu = 32f;

        // Phase 1 Dead Cells parity palette (#FFFFFF razor core + #7B1EFF crisp electric-violet corona)
        private static readonly Color CoreBoltStartColor = Color.white;                                  // #FFFFFF razor core
        private static readonly Color CoreBoltEndColor = new Color32(224, 248, 255, 255);                // #E0F8FF
        private static readonly Color OuterCoronaStartColor = new Color32(123, 30, 255, 212);            // #7B1EFF crisp corona
        private static readonly Color OuterCoronaEndColor = new Color32(123, 30, 255, 92);               // #7B1EFF
        private static readonly Color BranchStartColor = new Color32(220, 245, 255, 242);
        private static readonly Color BranchEndColor = new Color32(123, 30, 255, 0);
        private static readonly Color BeamBaseColor = new Color32(123, 30, 255, 61);                     // alpha <= 0.24
        private static readonly Color ImpactHaloBaseColor = new Color32(180, 145, 255, 82);              // alpha <= 0.32
        private static readonly Color Phase1StrikeLightDefaultColor = new Color32(156, 246, 255, 255);   // #9CF6FF

        // Phase 2 Crimson-Gold Eclipse palette (#FFF6D6 core, #D9A74A/#D12F3F corona & forks)
        private static readonly Color Phase2CoreBoltStartColor = new Color32(255, 246, 214, 255);        // #FFF6D6
        private static readonly Color Phase2CoreBoltEndColor = new Color32(255, 209, 102, 255);          // #FFD166
        private static readonly Color Phase2OuterCoronaStartColor = new Color(0.851f, 0.655f, 0.290f, 0.42f); // #D9A74A
        private static readonly Color Phase2OuterCoronaEndColor = new Color(0.820f, 0.184f, 0.247f, 0.24f);   // #D12F3F
        private static readonly Color Phase2BranchStartColor = new Color(0.851f, 0.655f, 0.290f, 0.94f);      // #D9A74A
        private static readonly Color Phase2BranchEndColor = new Color(0.820f, 0.184f, 0.247f, 0.0f);         // #D12F3F
        private static readonly Color Phase2BeamBaseColor = new Color(0.86f, 0.44f, 0.24f, 0.36f);
        private static readonly Color Phase2ImpactHaloBaseColor = new Color(0.96f, 0.68f, 0.28f, 0.78f);
        private static readonly Color Phase2StrikeLightColor = new Color32(255, 212, 122, 255);          // #FFD47A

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
            NormalizeBoltWidthCurves();
            ClearImmediate();
        }

        private void Update()
        {
            if (MenuPauseState.IsPaused)
            {
                return;
            }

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
            NormalizeBoltWidthCurves();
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
            _activePalette = DeathLightningPalette.Phase1SpectralCyan;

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
            float baseX = _impactTarget.x;

            // Strict orthogonal 32-PPU pixel staircase: paired vertices share exact snapped X on vertical drops
            // and exact snapped Y on horizontal ledges (zero diagonal tilt even when _skyOrigin.x != _impactTarget.x).
            float startX = SnapCoord(_skyOrigin.x);
            float endX = SnapCoord(baseX);
            float startY = SnapCoord(_skyOrigin.y);
            float endY = SnapCoord(_impactTarget.y);

            for (int i = 0; i < MainBoltPointCount; i++)
            {
                float frac = StaircaseFractions[i];
                float worldY = SnapCoord(Mathf.Lerp(startY, endY, frac));
                float worldX;
                if (i == 0)
                {
                    worldX = startX;
                }
                else if (i == MainBoltPointCount - 2)
                {
                    // Penultimate even vertex steps horizontally onto endX so final segment (10 -> 11) drops 100% vertically
                    worldY = _mainPoints[i - 1].y;
                    worldX = endX;
                }
                else if (i == MainBoltPointCount - 1)
                {
                    worldX = endX;
                }
                else if ((i & 1) == 1)
                {
                    // Odd vertex ends a vertical drop -> share previous vertex X!
                    worldX = _mainPoints[i - 1].x;
                }
                else
                {
                    // Even vertex ends a horizontal ledge -> share previous vertex Y and step X cleanly!
                    worldY = _mainPoints[i - 1].y;
                    worldX = SnapCoord(Mathf.Lerp(startX, endX, frac) + offsets[i]);
                }

                _mainPoints[i] = new Vector3(worldX, worldY, 0f);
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
            float x1 = SnapCoord(p0.x + delta.x * 0.34f);
            float y2 = SnapCoord(p0.y + delta.y * 0.44f);
            float x3 = SnapCoord(p0.x + delta.x * 0.72f + jagSign * 0.18f);
            float y4 = SnapCoord(p0.y + delta.y * 0.80f);
            Vector2 p5 = SnapToPixelGrid(p0 + delta);

            // Strict alternating horizontal/vertical segments (0 diagonal runs)
            buffer[0] = new Vector3(p0.x, p0.y, 0f);
            buffer[1] = new Vector3(x1, p0.y, 0f);
            buffer[2] = new Vector3(x1, y2, 0f);
            buffer[3] = new Vector3(x3, y2, 0f);
            buffer[4] = new Vector3(x3, y4, 0f);
            buffer[5] = new Vector3(p5.x, y4, 0f);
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
                float beamWidth = _activePalette == DeathLightningPalette.Phase2CrimsonGoldEclipse
                    ? Phase2BeamBaseWidthUnits
                    : BeamBaseWidthUnits;
                float scaleX = (beamWidth * 1.35f) / Mathf.Max(0.05f, spriteSize.x);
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
                _primaryBolt.numCornerVertices = 0;
                _primaryBolt.numCapVertices = 0;
                _primaryBolt.widthMultiplier = isPhase2
                    ? Mathf.Lerp(0.08f, 0.34f, clamped)
                    : Mathf.Lerp(0.10f, 0.20f, clamped);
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
                _outerGlowBolt.numCornerVertices = 0;
                _outerGlowBolt.numCapVertices = 0;
                _outerGlowBolt.widthMultiplier = isPhase2
                    ? Mathf.Lerp(0.45f, 1.35f, clamped)
                    : Mathf.Lerp(0.26f, 0.46f, clamped);
                Color s = coronaStart;
                Color e = coronaEnd;
                s.a *= glareIntensity;
                e.a *= glareIntensity;
                _outerGlowBolt.startColor = s;
                _outerGlowBolt.endColor = e;
            }

            ApplyBranchVisual(_branchLeft, coreIntensity * 0.90f, branchStart, branchEnd, isPhase2);
            ApplyBranchVisual(_branchRight, coreIntensity * (isPhase2 ? 0.85f : 0.86f), branchStart, branchEnd, isPhase2);

            if (_beamGlow != null)
            {
                _beamGlow.enabled = glareIntensity > 0.01f;
                Color c = beamBase;
                c.a = isPhase2
                    ? beamBase.a * glareIntensity
                    : Mathf.Min(0.24f, beamBase.a * glareIntensity);
                _beamGlow.color = c;
            }

            if (_impactHalo != null)
            {
                _impactHalo.enabled = glareIntensity > 0.01f;
                float haloStart = isPhase2 ? Phase2ImpactHaloStartScale : ImpactHaloStartScale;
                float haloEnd = isPhase2 ? Phase2ImpactHaloEndScale : ImpactHaloEndScale;
                float scale = Mathf.Lerp(haloStart, haloEnd, 1f - Mathf.Pow(1f - normalizedTime, 2f));
                _impactHalo.transform.localScale = new Vector3(scale, scale, 1f);
                Color c = impactHaloBase;
                c.a = isPhase2
                    ? impactHaloBase.a * glareIntensity
                    : Mathf.Min(0.32f, impactHaloBase.a * glareIntensity);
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

        private static void ApplyBranchVisual(LineRenderer line, float alpha01, Color startColor, Color endColor, bool isPhase2)
        {
            if (line == null)
            {
                return;
            }

            line.enabled = alpha01 > 0.01f;
            line.numCornerVertices = 0;
            line.numCapVertices = 0;
            line.widthMultiplier = isPhase2
                ? Mathf.Lerp(0.05f, 0.19f, alpha01)
                : Mathf.Lerp(0.05f, 0.14f, alpha01);
            Color s = startColor;
            Color e = endColor;
            s.a *= alpha01;
            line.startColor = s;
            line.endColor = e;
        }

        private void NormalizeBoltWidthCurves()
        {
            NormalizeWidthCurve(_primaryBolt);
            NormalizeWidthCurve(_outerGlowBolt);
            NormalizeWidthCurve(_branchLeft);
            NormalizeWidthCurve(_branchRight);
        }

        private static void NormalizeWidthCurve(LineRenderer line)
        {
            if (line == null)
            {
                return;
            }

            AnimationCurve curve = line.widthCurve;
            if (curve == null || curve.length == 0)
            {
                return;
            }

            Keyframe[] keys = curve.keys;
            float maxVal = 0f;
            for (int i = 0; i < keys.Length; i++)
            {
                if (keys[i].value > maxVal)
                {
                    maxVal = keys[i].value;
                }
            }

            if (maxVal > 1e-4f && maxVal < 0.99f)
            {
                for (int i = 0; i < keys.Length; i++)
                {
                    keys[i].value = Mathf.Clamp01(keys[i].value / maxVal);
                }

                line.widthCurve = new AnimationCurve(keys);
            }
        }

        private static float SnapCoord(float v)
        {
            return Mathf.Round(v * PixelGridPpu) / PixelGridPpu;
        }

        private static Vector2 SnapToPixelGrid(Vector2 p)
        {
            return new Vector2(SnapCoord(p.x), SnapCoord(p.y));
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
