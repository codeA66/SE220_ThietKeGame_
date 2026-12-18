using System;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Player.StateMachine;
using DeadCells.Player.StateMachine.States;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.Player
{
    /// <summary>
    /// Authentic Dead Cells Beheaded flame-head mirroring <c>tool/HeroHead.hx</c> + <c>en/Hero.hx</c>:
    /// - Per-frame <c>headBone</c> tracking via <see cref="BeheadedHeadTrackTable"/> (all Player, Bow, Roll,
    ///   Attack, Stun, Climb, and Scroll <c>Carry_00..11</c> frames).
    /// - Organic layered dark obsidian smoke, deep homunculus inner flecks, crimson-orange-gold flame wisps,
    ///   spring-damped velocity-trailing smoke/flame tail blobs, and a crisp glowing golden single eye
    ///   (<c>fxSmallStar</c> rotated 90 deg) with periodic <c>eyeShine</c> glint.
    /// - Flips sorting order cleanly behind the hero body on <c>behindBody</c> frames.
    /// - Seamless external pose override for <c>ScrollPickupPresentation</c> (<c>Carry_00..11</c>).
    /// Zero per-frame heap allocations; never mutates BoxCollider2D, Rigidbody2D, or PlayerMovementConfig.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerFlameHead : MonoBehaviour
    {
        private const string EmissiveHdrShaderName = "DeadCells/EmissiveHdr2D";
        private const float SpritePpu = 32f;

        private const int SmokeTrailBlobCount = 4;
        private const int FlameTrailBlobCount = 3;
        private const int DarkParticlePoolCount = 10;
        private const int AdditiveParticlePoolCount = 14;
        private const int TotalParticleCount = DarkParticlePoolCount + AdditiveParticlePoolCount;

        private const float EmitIntervalIdle = 0.042f;
        private const float EmitIntervalMoving = 0.026f;
        private const float EyeGlintDuration = 0.24f;
        private const float EyeGlintMinCooldown = 3.0f;
        private const float EyeGlintMaxCooldown = 12.0f;
        private const float TeleportSnapDistanceSq = 4.0f;
        private const float MaxParticleLagRadius = 1.35f;

        // Authentic Dead Cells data.cdb BaseFlame colors:
        // BaseHeadHomunculus = 0x1F4B2E (2050862), BaseHeadEyeCore = 0xC71F3D (13049661)
        private static readonly Color HomunculusTealColor = new Color(0.122f, 0.294f, 0.180f, 0.92f);
        private static readonly Color CrimsonEyeAuraColor = new Color(0.780f, 0.122f, 0.239f, 1.0f);

        private static readonly int DstBlendId = Shader.PropertyToID("_DstBlend");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int PulseSpeedId = Shader.PropertyToID("_PulseSpeed");
        private static readonly int PulseAmountId = Shader.PropertyToID("_PulseAmount");

        private static SpriteRenderer s_externalPoseOverride;

        private struct FlameParticle
        {
            public bool Active;
            public bool IsAdditive;
            public bool IsHomunculus;
            public bool UseFireSprite;
            public Vector2 WorldPos;
            public Vector2 Velocity;
            public float Age;
            public float Lifetime;
            public float StartScale;
            public float EndScale;
            public float BaseAlpha;
            public float Phase;
            public float RotationDeg;
            public float AngularVelDeg;
            public Color Tint;
        }

        [Header("References (Auto-Resolved If Null)")]
        [SerializeField] private PlayerController _controller;
        [SerializeField] private PlayerSpawnHead _spawnHead;
        [SerializeField] private SpriteRenderer _visual;
        [SerializeField] private Health _health;

        [Header("Visual Foot Lift (Visual Child Only)")]
        [Tooltip("Subtle upward offset applied strictly to the Visual child SpriteRenderer (default 2 px at 32 PPU).")]
        [SerializeField] private float _visualFootLiftY = 0.0625f;

        [Header("Fallback Neck Anchor & Palette")]
        [SerializeField] private Vector2 _standingNeckOffset = new Vector2(0.0f, 1.5625f);
        [SerializeField] private Vector2 _crouchNeckOffset = new Vector2(-0.09375f, 0.84375f);
        [SerializeField] private Color _plumeBaseColor = new Color(0.094f, 0.071f, 0.133f, 0.96f);
        [SerializeField] private Color _flameCoreColor = new Color(0.95f, 0.88f, 0.72f, 1.0f);
        [SerializeField] private Color _flameGoldColor = new Color(1.0f, 0.745f, 0.0f, 1.0f);
        [SerializeField] private Color _flameEmberColor = new Color(1.0f, 0.44f, 0.08f, 1.0f);
        [SerializeField] private Color _eyeColor = new Color(1.0f, 0.745f, 0.0f, 1.0f);

        private PlayerContext _context;
        private GroundedContactShadow2D _contactShadow;

        private GameObject _rigRoot;
        private Transform _rigTransform;
        private SpriteRenderer _eyeAuraRenderer;
        private SpriteRenderer _eyeSocketRenderer;
        private SpriteRenderer _eyeRenderer;
        private SpriteRenderer _eyeGlintRenderer;
        private SpriteRenderer _motionStreakRenderer;
        private SpriteRenderer[] _smokeTrailRenderers;
        private SpriteRenderer[] _flameTrailRenderers;
        private SpriteRenderer[] _particleRenderers;

        private readonly Vector2[] _smokeTrailWorld = new Vector2[SmokeTrailBlobCount];
        private readonly Vector2[] _flameTrailWorld = new Vector2[FlameTrailBlobCount];
        private readonly FlameParticle[] _particles = new FlameParticle[TotalParticleCount];

        private Vector3 _visualBaseLocalPos;
        private bool _hasCapturedVisualBase;
        private bool _isVisible;
        private bool _hasLastHeadWorldPos;
        private Vector2 _lastHeadWorldPos;
        private float _eyeDir = 0.5f;
        private float _elapsed;
        private float _emitTimer;
        private float _nextGlintAt;
        private float _glintElapsed = -1f;
        private int _darkCursor;
        private int _additiveCursor;
        private uint _rngState = 0x5EEDBEEFu;

        private int _lastSortingLayerId = int.MinValue;
        private int _lastBodySortingOrder = int.MinValue;
        private bool _lastBehindBody;
        private string _lastTrackedSpriteName;

        // Shared extracted fxCommon sprites (loaded from Resources with crisp procedural fallbacks)
        private static bool s_resourcesLoaded;
        private static Sprite s_resDotWhite;
        private static Sprite s_resDotLarge;
        private static Sprite s_resEyeStar;
        private static Sprite s_resGoldSpark;
        private static Sprite s_resLineWhite;
        private static Sprite[] s_resDirt;
        private static Sprite[] s_resFireRise;
        private static Sprite[] s_resFireCore;

        // Procedural fallback sprites (used only if extracted PNGs are not yet imported by Unity)
        private static Texture2D s_fallbackSoftBlobTex;
        private static Sprite s_fallbackSoftBlobSprite;
        private static Texture2D s_fallbackDotTex;
        private static Sprite s_fallbackDotSprite;
        private static Texture2D s_fallbackEyeTex;
        private static Sprite s_fallbackEyeSprite;
        private static Texture2D s_fallbackStreakTex;
        private static Sprite s_fallbackStreakSprite;
        private static Material s_hdrAdditiveMat;
        private static bool s_hdrShaderSearched;

        public float VisualFootLiftY => _visualFootLiftY;
        public bool IsFlameVisible => _isVisible;
        public bool IsHeadBehindBody => _lastBehindBody;
        public Vector2 CurrentHeadWorldPosition => _rigTransform != null ? (Vector2)_rigTransform.position : Vector2.zero;
        public string CurrentTrackedSpriteName => _lastTrackedSpriteName;

        /// <summary>
        /// Allows presentation controllers (e.g., <c>ScrollPickupPresentation</c>) to hand off the
        /// active pose renderer (<c>Carry_00..11</c>) while temporarily hiding the hero's default Visual renderer.
        /// </summary>
        public static void SetExternalPoseOverride(SpriteRenderer poseRenderer)
        {
            s_externalPoseOverride = poseRenderer;
        }

        /// <summary>
        /// Releases an active external pose override if it matches <paramref name="poseRenderer"/> (or unconditionally if null).
        /// </summary>
        public static void ClearExternalPoseOverride(SpriteRenderer poseRenderer)
        {
            if (poseRenderer == null || s_externalPoseOverride == poseRenderer)
                s_externalPoseOverride = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_externalPoseOverride = null;
            s_resourcesLoaded = false;
            s_resDotWhite = null;
            s_resDotLarge = null;
            s_resEyeStar = null;
            s_resGoldSpark = null;
            s_resLineWhite = null;
            s_resDirt = null;
            s_resFireRise = null;
            s_resFireCore = null;

            DestroyStatic(s_fallbackSoftBlobSprite);
            DestroyStatic(s_fallbackSoftBlobTex);
            DestroyStatic(s_fallbackDotSprite);
            DestroyStatic(s_fallbackDotTex);
            DestroyStatic(s_fallbackEyeSprite);
            DestroyStatic(s_fallbackEyeTex);
            DestroyStatic(s_fallbackStreakSprite);
            DestroyStatic(s_fallbackStreakTex);
            DestroyStatic(s_hdrAdditiveMat);

            s_fallbackSoftBlobSprite = null;
            s_fallbackSoftBlobTex = null;
            s_fallbackDotSprite = null;
            s_fallbackDotTex = null;
            s_fallbackEyeSprite = null;
            s_fallbackEyeTex = null;
            s_fallbackStreakSprite = null;
            s_fallbackStreakTex = null;
            s_hdrAdditiveMat = null;
            s_hdrShaderSearched = false;
        }

        private static void DestroyStatic(UnityEngine.Object obj)
        {
            if (obj == null)
                return;
            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
        }

        private void Awake()
        {
            ResolveReferences();
            CaptureVisualBaseIfNeeded();
            BuildRigIfNeeded();
            _nextGlintAt = NextRange(EyeGlintMinCooldown, EyeGlintMaxCooldown);
            SetRigVisible(false);
        }

        private void Start()
        {
            ResolveReferences();
            CaptureVisualBaseIfNeeded();
            EnsureContactShadow();
            ApplyVisualFootLift();
            BuildRigIfNeeded();
            RefreshRig(0f);
        }

        private void OnEnable()
        {
            ResolveReferences();
            CaptureVisualBaseIfNeeded();
            ApplyVisualFootLift();
        }

        private void LateUpdate()
        {
            if (_context == null && _controller != null)
                _context = _controller.Context;
            if (_visual == null)
                ResolveVisualRenderer();

            ApplyVisualFootLift();

            bool externalPoseActive = IsExternalPoseOverrideActive();
            float dt;
            if (externalPoseActive)
                dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            else
                dt = MenuPauseState.IsPaused ? 0f : Mathf.Min(Time.deltaTime, 0.05f);

            RefreshRig(dt);
        }

        private void OnDisable()
        {
            SetRigVisible(false);
            RestoreVisualFootLift();
        }

        private void OnDestroy()
        {
            RestoreVisualFootLift();
            if (_rigRoot != null)
            {
                if (Application.isPlaying)
                    Destroy(_rigRoot);
                else
                    DestroyImmediate(_rigRoot);
                _rigRoot = null;
                _rigTransform = null;
                _eyeAuraRenderer = null;
                _eyeSocketRenderer = null;
                _eyeRenderer = null;
                _eyeGlintRenderer = null;
                _motionStreakRenderer = null;
                _smokeTrailRenderers = null;
                _flameTrailRenderers = null;
                _particleRenderers = null;
            }
        }

        private void ResolveReferences()
        {
            if (_controller == null)
                _controller = GetComponent<PlayerController>();
            if (_controller != null && _context == null)
                _context = _controller.Context;
            if (_spawnHead == null)
                _spawnHead = GetComponentInChildren<PlayerSpawnHead>(true);
            if (_health == null)
                _health = _controller != null && _controller.Health != null
                    ? _controller.Health
                    : GetComponent<Health>();

            ResolveVisualRenderer();
        }

        private void ResolveVisualRenderer()
        {
            if (_visual != null)
                return;

            if (_context != null && _context.Sprite != null)
            {
                _visual = _context.Sprite;
                return;
            }

            Transform visualChild = transform.Find("Visual");
            if (visualChild != null)
            {
                _visual = visualChild.GetComponent<SpriteRenderer>();
                if (_visual != null)
                    return;
            }

            SpriteRenderer[] renderers = GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                SpriteRenderer candidate = renderers[i];
                if (candidate == null)
                    continue;
                if (_spawnHead != null && candidate.transform.IsChildOf(_spawnHead.transform))
                    continue;
                if (_rigTransform != null && candidate.transform.IsChildOf(_rigTransform))
                    continue;
                if (string.Equals(candidate.gameObject.name, "PerfectDodgeGhost", StringComparison.Ordinal) ||
                    string.Equals(candidate.gameObject.name, "ContactShadow", StringComparison.Ordinal))
                    continue;

                _visual = candidate;
                return;
            }
        }

        private bool IsExternalPoseOverrideActive()
        {
            return s_externalPoseOverride != null &&
                   s_externalPoseOverride.enabled &&
                   s_externalPoseOverride.gameObject.activeInHierarchy;
        }

        private SpriteRenderer ResolveActiveVisualRenderer(out bool isExternalPose)
        {
            if (IsExternalPoseOverrideActive())
            {
                isExternalPose = true;
                return s_externalPoseOverride;
            }

            isExternalPose = false;
            return _visual;
        }

        private void CaptureVisualBaseIfNeeded()
        {
            if (_visual == null || _hasCapturedVisualBase)
                return;

            _visualBaseLocalPos = _visual.transform.localPosition;
            _hasCapturedVisualBase = true;
        }

        private void ApplyVisualFootLift()
        {
            if (_visual == null)
                return;
            CaptureVisualBaseIfNeeded();

            Transform visualTransform = _visual.transform;
            Vector3 localPos = visualTransform.localPosition;
            float targetY = _visualBaseLocalPos.y + _visualFootLiftY;
            if (Mathf.Abs(localPos.y - targetY) > 1e-5f)
                visualTransform.localPosition = new Vector3(localPos.x, targetY, localPos.z);
        }

        private void RestoreVisualFootLift()
        {
            if (_visual == null || !_hasCapturedVisualBase)
                return;

            Transform visualTransform = _visual.transform;
            Vector3 localPos = visualTransform.localPosition;
            visualTransform.localPosition = new Vector3(localPos.x, _visualBaseLocalPos.y, localPos.z);
        }

        private void EnsureContactShadow()
        {
            if (_contactShadow == null)
                _contactShadow = GetComponent<GroundedContactShadow2D>();

            LayerMask groundMask = _context != null && _context.GroundMask.value != 0
                ? _context.GroundMask
                : LayerMask.GetMask("Ground", "Platform", "OneWayPlatform", "Default");

            if (_contactShadow == null)
            {
                _contactShadow = gameObject.AddComponent<GroundedContactShadow2D>();
                _contactShadow.Configure(transform, groundMask, new Vector2(0.84f, 0.24f), 0.68f, 5.5f);
            }
            else
            {
                _contactShadow.Configure(
                    transform,
                    groundMask,
                    _contactShadow.GroundedScale,
                    _contactShadow.GroundedAlpha,
                    _contactShadow.MaxHeightUnits);
            }
        }

        private bool ShouldShowFlameHead(SpriteRenderer activeVisual, bool isExternalPose)
        {
            if (activeVisual == null || !activeVisual.enabled || !activeVisual.gameObject.activeInHierarchy)
                return false;
            if (_health != null && !_health.IsAlive)
                return false;
            if (!isExternalPose && _spawnHead != null && _spawnHead.Renderer != null && _spawnHead.Renderer.enabled)
                return false;

            if (!isExternalPose)
            {
                IPlayerState currentState = _controller != null ? _controller.CurrentState : null;
                if (currentState is PlayerSpawnState ||
                    currentState is PlayerChokeState ||
                    currentState is PlayerDeadState)
                    return false;
            }

            Sprite currentSprite = activeVisual.sprite;
            if (currentSprite != null)
            {
                string spriteName = currentSprite.name;
                if (string.Equals(spriteName, "rebirthHeadless_00", StringComparison.Ordinal) ||
                    string.Equals(spriteName, "spawnHead_00", StringComparison.Ordinal))
                    return false;
            }

            return true;
        }

        private void RefreshRig(float dt)
        {
            BuildRigIfNeeded();
            if (_rigTransform == null)
                return;

            SpriteRenderer activeVisual = ResolveActiveVisualRenderer(out bool isExternalPose);
            if (!ShouldShowFlameHead(activeVisual, isExternalPose))
            {
                if (_isVisible)
                    SetRigVisible(false);
                _hasLastHeadWorldPos = false;
                return;
            }

            int facing = ResolveFacing(activeVisual, isExternalPose);
            Vector2 velocity = isExternalPose ? Vector2.zero : (_context != null ? _context.Velocity : Vector2.zero);
            bool crouching = !isExternalPose && IsCrouching();

            Sprite activeSprite = activeVisual.sprite;
            string spriteName = activeSprite != null ? activeSprite.name : null;
            _lastTrackedSpriteName = spriteName;
            bool isCarryPose = isExternalPose ||
                               (!string.IsNullOrEmpty(spriteName) &&
                                spriteName.StartsWith("Carry_", StringComparison.Ordinal));

            bool behindBody;
            Vector2 localAnchor = ComputeHeadAnchorLocal(activeSprite, facing, crouching, out behindBody);
            Vector3 worldAnchor3 = activeVisual.transform.TransformPoint(new Vector3(localAnchor.x, localAnchor.y, 0f));
            Vector2 headWorldPos = new Vector2(worldAnchor3.x, worldAnchor3.y);

            bool justAppeared = !_isVisible;
            if (justAppeared)
            {
                _isVisible = true;
                _emitTimer = 0f;
                _eyeDir = facing * 0.5f;
                ResetTrailPositions(headWorldPos);
                _lastHeadWorldPos = headWorldPos;
                _hasLastHeadWorldPos = true;
                SetCoreRenderersEnabled(true);
            }

            Vector2 headDelta = _hasLastHeadWorldPos ? headWorldPos - _lastHeadWorldPos : Vector2.zero;
            if (headDelta.sqrMagnitude > TeleportSnapDistanceSq)
            {
                ResetTrailPositions(headWorldPos);
                ClearActiveParticles();
                headDelta = Vector2.zero;
            }

            _rigTransform.position = new Vector3(headWorldPos.x, headWorldPos.y, activeVisual.transform.position.z);

            ApplySorting(activeVisual.sortingLayerID, activeVisual.sortingOrder, behindBody);

            if (dt > 0f)
                _elapsed += dt;

            // Smooth HeroHead.hx eyeDir tracking (lerp toward facing * (isMoving ? 0.75 : 0.5))
            bool isMoving = velocity.sqrMagnitude > 0.25f || (dt > 0f && (headDelta.sqrMagnitude / (dt * dt)) > 1.25f);
            float targetEyeDir = facing * (isMoving ? 0.75f : 0.5f);
            if (dt > 0f)
            {
                float eyeSmooth = 1f - Mathf.Exp(-18f * dt);
                _eyeDir = Mathf.Lerp(_eyeDir, targetEyeDir, eyeSmooth);
            }
            else
            {
                _eyeDir = targetEyeDir;
            }

            // Gentle WCAG-safe breathing pulse (< 2 Hz)
            float breathe = 0.5f + 0.5f * Mathf.Sin(_elapsed * 1.65f * Mathf.PI * 2f);

            UpdateSpringTrailBlobs(dt, headWorldPos, facing, velocity, breathe);
            UpdateMotionStreak(headWorldPos, headDelta, dt, justAppeared, behindBody);
            UpdateSingleGoldenEye(dt, facing, velocity, breathe, behindBody, isCarryPose);
            UpdateFlameParticles(dt, justAppeared, headWorldPos, facing, velocity, isMoving);

            _lastHeadWorldPos = headWorldPos;
            _hasLastHeadWorldPos = true;
        }

        private int ResolveFacing(SpriteRenderer activeVisual, bool isExternalPose)
        {
            if (isExternalPose && activeVisual != null)
                return activeVisual.flipX ? -1 : 1;
            if (activeVisual != null)
                return activeVisual.flipX ? -1 : 1;
            if (_context != null)
                return _context.FacingDirection >= 0 ? 1 : -1;
            return 1;
        }

        private bool IsCrouching()
        {
            IPlayerState state = _controller != null ? _controller.CurrentState : null;
            if (state is PlayerCrouchState)
                return true;
            return _context != null && _context.IsGrounded && _context.IsCrouchHeld;
        }

        private Vector2 ComputeHeadAnchorLocal(Sprite activeSprite, int facing, bool crouching, out bool behindBody)
        {
            float headCenterLift = BeheadedHeadTrackTable.HeadCenterLiftUnits;
            if (BeheadedHeadTrackTable.TryGetSample(activeSprite, out HeadTrackSample sample))
            {
                behindBody = sample.BehindBody;
                // Dead Cells HeroHead.hx: headNormalSb.y = hero.get_headY() - 3.0 (3 px up in Y-up Unity space).
                return new Vector2(sample.LocalOffset.x * facing, sample.LocalOffset.y + headCenterLift);
            }

            behindBody = false;
            Vector2 fallback = crouching ? _crouchNeckOffset : _standingNeckOffset;
            return new Vector2(fallback.x * facing, fallback.y + headCenterLift);
        }

        private void ApplySorting(int layerId, int bodyOrder, bool behindBody)
        {
            if (layerId == _lastSortingLayerId &&
                bodyOrder == _lastBodySortingOrder &&
                behindBody == _lastBehindBody)
                return;

            _lastSortingLayerId = layerId;
            _lastBodySortingOrder = bodyOrder;
            _lastBehindBody = behindBody;

            // When behindBody == true, draw immediately behind the active body renderer on the same sorting layer.
            int baseOrder = behindBody ? bodyOrder - 7 : bodyOrder + 1;

            int trailDarkOrder = baseOrder;
            int darkParticleOrder = baseOrder + 1;
            int trailFlameOrder = baseOrder + 2;
            int additiveParticleOrder = baseOrder + 3;
            int eyeAuraOrder = baseOrder + 4;
            int eyeOrder = baseOrder + 5;
            int glintOrder = baseOrder + 6;

            SetRendererSorting(_motionStreakRenderer, layerId, trailDarkOrder);
            for (int i = 0; i < SmokeTrailBlobCount; i++)
                SetRendererSorting(_smokeTrailRenderers[i], layerId, trailDarkOrder);
            for (int i = 0; i < FlameTrailBlobCount; i++)
                SetRendererSorting(_flameTrailRenderers[i], layerId, trailFlameOrder);

            for (int i = 0; i < DarkParticlePoolCount; i++)
                SetRendererSorting(_particleRenderers[i], layerId, darkParticleOrder);
            for (int i = DarkParticlePoolCount; i < TotalParticleCount; i++)
                SetRendererSorting(_particleRenderers[i], layerId, additiveParticleOrder);

            SetRendererSorting(_eyeAuraRenderer, layerId, eyeAuraOrder);
            SetRendererSorting(_eyeSocketRenderer, layerId, eyeAuraOrder);
            SetRendererSorting(_eyeRenderer, layerId, eyeOrder);
            SetRendererSorting(_eyeGlintRenderer, layerId, glintOrder);
        }

        private static void SetRendererSorting(SpriteRenderer sr, int layerId, int order)
        {
            if (sr == null)
                return;
            sr.sortingLayerID = layerId;
            sr.sortingOrder = order;
        }

        private void ResetTrailPositions(Vector2 headWorldPos)
        {
            for (int i = 0; i < SmokeTrailBlobCount; i++)
                _smokeTrailWorld[i] = headWorldPos + new Vector2(0f, i * 0.045f);
            for (int i = 0; i < FlameTrailBlobCount; i++)
                _flameTrailWorld[i] = headWorldPos + new Vector2(0f, 0.04f + i * 0.05f);
        }

        private void ClearActiveParticles()
        {
            if (_particleRenderers == null)
                return;
            for (int i = 0; i < TotalParticleCount; i++)
            {
                _particles[i].Active = false;
                if (_particleRenderers[i] != null)
                {
                    _particleRenderers[i].enabled = false;
                    _particleRenderers[i].transform.localPosition = Vector3.zero;
                }
            }
        }

        private void UpdateSpringTrailBlobs(float dt, Vector2 headWorldPos, int facing, Vector2 velocity, float breathe)
        {
            // Smoke trail chain: blob 0 hugs the organic dark head mass; blobs 1..3 lag smoothly opposite movement
            // and rise gently into a wispy flame plume when idle — zero hard circular collar ring.
            Vector2 velLag = new Vector2(
                Mathf.Clamp(-velocity.x * 0.018f, -0.22f, 0.22f),
                Mathf.Clamp(-velocity.y * 0.012f, -0.14f, 0.16f));

            for (int i = 0; i < SmokeTrailBlobCount; i++)
            {
                float frac = i / (float)(SmokeTrailBlobCount - 1);
                float sway = Mathf.Sin(_elapsed * (6.2f + i * 1.4f) + i * 1.35f) * (0.012f + frac * 0.028f);
                Vector2 restOffset = new Vector2(
                    sway - facing * (0.018f + frac * 0.04f) + velLag.x * (0.5f + frac),
                    0.015f + frac * 0.165f + velLag.y * frac);

                Vector2 target = i == 0
                    ? headWorldPos + restOffset
                    : _smokeTrailWorld[i - 1] + (restOffset - new Vector2(-facing * 0.015f, 0.015f)) * 0.45f;

                if (dt > 0f)
                {
                    float stiffness = Mathf.Lerp(34f, 15f, frac);
                    float k = 1f - Mathf.Exp(-stiffness * dt);
                    _smokeTrailWorld[i] = Vector2.Lerp(_smokeTrailWorld[i], target, k);
                }
                else
                {
                    _smokeTrailWorld[i] = target;
                }

                // Clamp lag so high-speed knocks never pull the dark core too far off the neck.
                Vector2 rel = _smokeTrailWorld[i] - headWorldPos;
                float maxR = 0.09f + i * 0.16f;
                if (rel.sqrMagnitude > maxR * maxR)
                {
                    rel = rel.normalized * maxR;
                    _smokeTrailWorld[i] = headWorldPos + rel;
                }

                SpriteRenderer sr = _smokeTrailRenderers[i];
                if (sr == null)
                    continue;

                sr.enabled = true;
                sr.transform.localPosition = new Vector3(rel.x, rel.y, 0f);
                float pulse = 1f + (breathe - 0.5f) * (0.08f + frac * 0.06f);
                float baseScale = i == 0 ? 0.88f : Mathf.Lerp(0.78f, 0.44f, frac);
                sr.transform.localScale = new Vector3(baseScale * pulse, baseScale * (1.06f + frac * 0.18f) * pulse, 1f);
                sr.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(_elapsed * 4.5f + i * 2.1f) * 18f);
                float alpha = Mathf.Lerp(0.95f, 0.58f, frac);
                sr.color = new Color(_plumeBaseColor.r, _plumeBaseColor.g, _plumeBaseColor.b, alpha);
            }

            // Inner crimson-orange-gold additive flame trail chain nestled inside/rising from the dark smoke.
            for (int i = 0; i < FlameTrailBlobCount; i++)
            {
                float frac = i / (float)(FlameTrailBlobCount - 1);
                float sway = Mathf.Cos(_elapsed * (8.5f + i * 1.9f) + i * 1.7f) * (0.015f + frac * 0.032f);
                Vector2 target = i == 0
                    ? headWorldPos + new Vector2(sway + _eyeDir * 0.025f, 0.045f)
                    : _flameTrailWorld[i - 1] + new Vector2(sway + velLag.x * 0.55f, 0.065f + velLag.y * 0.35f);

                if (dt > 0f)
                {
                    float stiffness = Mathf.Lerp(28f, 13f, frac);
                    float k = 1f - Mathf.Exp(-stiffness * dt);
                    _flameTrailWorld[i] = Vector2.Lerp(_flameTrailWorld[i], target, k);
                }
                else
                {
                    _flameTrailWorld[i] = target;
                }

                Vector2 rel = _flameTrailWorld[i] - headWorldPos;
                float maxR = 0.14f + i * 0.18f;
                if (rel.sqrMagnitude > maxR * maxR)
                {
                    rel = rel.normalized * maxR;
                    _flameTrailWorld[i] = headWorldPos + rel;
                }

                SpriteRenderer sr = _flameTrailRenderers[i];
                if (sr == null)
                    continue;

                sr.enabled = true;
                sr.transform.localPosition = new Vector3(rel.x, rel.y, 0f);
                float scale = Mathf.Lerp(0.56f, 0.32f, frac) * (0.94f + 0.12f * breathe);
                sr.transform.localScale = new Vector3(scale, scale * 1.18f, 1f);
                sr.transform.localRotation = Quaternion.Euler(0f, 0f, sway * 420f);
                Color flameCol = i == 0
                    ? Color.Lerp(CrimsonEyeAuraColor, _flameEmberColor, 0.45f)
                    : i == 1
                        ? _flameEmberColor
                        : _flameGoldColor;
                float flicker = 0.86f + 0.14f * Mathf.Sin(_elapsed * 11f + i * 2.3f);
                sr.color = new Color(flameCol.r, flameCol.g, flameCol.b, Mathf.Lerp(0.72f, 0.42f, frac) * flicker);
            }
        }

        private void UpdateMotionStreak(Vector2 headWorldPos, Vector2 headDelta, float dt, bool justAppeared, bool behindBody)
        {
            if (_motionStreakRenderer == null)
                return;

            // Suppress streak on first frame, zero-dt frames, or pure single-frame vertical pose drops
            // (e.g., Idle -> Roll/Crouch anchor snap) so fxLineWhite never flashes below the body.
            float dist = headDelta.magnitude;
            bool verticalPoseDrop = Mathf.Abs(headDelta.y) > 0.30f && Mathf.Abs(headDelta.x) < 0.15f;
            if (justAppeared || dt <= 0f || dist < 0.045f || verticalPoseDrop)
            {
                _motionStreakRenderer.enabled = false;
                return;
            }

            float angleDeg = Mathf.Atan2(headDelta.y, headDelta.x) * Mathf.Rad2Deg;
            float clampedDist = Mathf.Min(dist, 0.55f);
            _motionStreakRenderer.enabled = true;
            _motionStreakRenderer.transform.localPosition = new Vector3(-headDelta.x * 0.5f, -headDelta.y * 0.5f, 0f);
            _motionStreakRenderer.transform.localRotation = Quaternion.Euler(0f, 0f, angleDeg);
            _motionStreakRenderer.transform.localScale = new Vector3(Mathf.Clamp(clampedDist * 3.0f, 0.35f, 1.45f), 0.72f, 1f);
            float alpha = Mathf.Clamp01(dist * 5.0f) * (behindBody ? 0.35f : 0.62f);
            _motionStreakRenderer.color = new Color(_plumeBaseColor.r, _plumeBaseColor.g, _plumeBaseColor.b, alpha);
        }

        private void UpdateSingleGoldenEye(
            float dt,
            int facing,
            Vector2 velocity,
            float breathe,
            bool behindBody,
            bool isCarryPose)
        {
            // Faithful HeroHead.hx eye offset: x = headX + (1 + eyeDir * 5) px, y = headY + (1 - sign(vy)) px
            float eyeOffsetX = (1f * facing + _eyeDir * 4.5f) / SpritePpu;
            float verticalSign = velocity.y > 0.6f ? 1f : (velocity.y < -0.6f ? -1f : 0f);
            float eyeOffsetY = (1.0f + verticalSign + (isCarryPose ? 2.5f : 0f)) / SpritePpu + (breathe - 0.5f) * 0.012f;

            // Authentic HeroHead.hx: fxSmallStar rotated 90 deg (1.57 rad), tilting slightly with vertical velocity / carryItem.
            float tiltRad = verticalSign * facing * -0.18f + (isCarryPose ? 0.2f * facing : 0f);
            float eyeRotDeg = 90f + tiltRad * Mathf.Rad2Deg;
            float eyeAlpha = behindBody ? 0.52f : (0.92f + 0.08f * Mathf.Cos(_elapsed * 6.5f));

            if (_eyeAuraRenderer != null)
            {
                _eyeAuraRenderer.enabled = true;
                _eyeAuraRenderer.transform.localPosition = new Vector3(eyeOffsetX * 0.85f, eyeOffsetY, 0f);
                float auraScale = 0.58f + 0.08f * breathe;
                _eyeAuraRenderer.transform.localScale = new Vector3(auraScale, auraScale, 1f);
                _eyeAuraRenderer.color = new Color(
                    CrimsonEyeAuraColor.r,
                    CrimsonEyeAuraColor.g,
                    CrimsonEyeAuraColor.b,
                    (behindBody ? 0.30f : 0.58f));
            }

            if (_eyeSocketRenderer != null)
            {
                _eyeSocketRenderer.enabled = true;
                _eyeSocketRenderer.transform.localPosition = new Vector3(eyeOffsetX, eyeOffsetY, 0f);
                _eyeSocketRenderer.transform.localScale = new Vector3(0.42f, 0.36f, 1f);
                _eyeSocketRenderer.color = new Color(0.05f, 0.03f, 0.08f, behindBody ? 0.45f : 0.88f);
            }

            if (_eyeRenderer != null)
            {
                _eyeRenderer.enabled = true;
                _eyeRenderer.transform.localPosition = new Vector3(eyeOffsetX, eyeOffsetY, 0f);
                _eyeRenderer.transform.localRotation = Quaternion.Euler(0f, 0f, eyeRotDeg);
                float eyeScale = s_resEyeStar != null ? 0.62f : 0.92f;
                _eyeRenderer.transform.localScale = new Vector3(eyeScale, eyeScale, 1f);
                _eyeRenderer.flipX = false;
                _eyeRenderer.color = new Color(_eyeColor.r, _eyeColor.g, _eyeColor.b, eyeAlpha);
            }

            UpdateEyeGlint(dt, eyeOffsetX, eyeOffsetY, eyeRotDeg, behindBody);
        }

        private void UpdateEyeGlint(float dt, float eyeOffsetX, float eyeOffsetY, float baseRotDeg, bool behindBody)
        {
            if (_eyeGlintRenderer == null)
                return;

            if (dt > 0f)
            {
                if (_glintElapsed >= 0f)
                {
                    _glintElapsed += dt;
                    if (_glintElapsed >= EyeGlintDuration)
                    {
                        _glintElapsed = -1f;
                        _nextGlintAt = _elapsed + NextRange(EyeGlintMinCooldown, EyeGlintMaxCooldown);
                    }
                }
                else if (_elapsed >= _nextGlintAt)
                {
                    _glintElapsed = 0f;
                }
            }

            if (_glintElapsed < 0f || behindBody)
            {
                _eyeGlintRenderer.enabled = false;
                return;
            }

            float k = Mathf.Clamp01(_glintElapsed / EyeGlintDuration);
            float open = Mathf.Sin(k * Mathf.PI);
            _eyeGlintRenderer.enabled = open > 0.04f;
            _eyeGlintRenderer.transform.localPosition = new Vector3(eyeOffsetX, eyeOffsetY, 0f);
            _eyeGlintRenderer.transform.localRotation = Quaternion.Euler(0f, 0f, baseRotDeg + k * 42f);
            float glintScale = (s_resGoldSpark != null ? 0.55f : 0.45f) + 0.65f * open;
            _eyeGlintRenderer.transform.localScale = new Vector3(glintScale, glintScale, 1f);
            Color glintCol = Color.Lerp(_eyeColor, _flameCoreColor, 0.5f);
            _eyeGlintRenderer.color = new Color(glintCol.r, glintCol.g, glintCol.b, open * 0.95f);
        }

        private void UpdateFlameParticles(
            float dt,
            bool seedBurst,
            Vector2 headWorldPos,
            int facing,
            Vector2 velocity,
            bool isMoving)
        {
            if (seedBurst)
            {
                for (int s = 0; s < 5; s++)
                {
                    SpawnDarkSmokeParticle(headWorldPos, facing, velocity, s == 0);
                    SpawnAdditiveFlameParticle(headWorldPos, facing, velocity, isMoving);
                }

                for (int i = 0; i < TotalParticleCount; i++)
                {
                    if (_particles[i].Active)
                    {
                        float seedAge = _particles[i].Lifetime * NextRange(0.10f, 0.45f);
                        _particles[i].Age = seedAge;
                        _particles[i].WorldPos += _particles[i].Velocity * (seedAge * 0.65f);
                    }
                }
            }

            if (dt > 0f)
            {
                float interval = isMoving ? EmitIntervalMoving : EmitIntervalIdle;
                _emitTimer += dt;
                int emitGuard = 0;
                while (_emitTimer >= interval && emitGuard < 3)
                {
                    _emitTimer -= interval;
                    emitGuard++;
                    bool homunculus = NextFloat() < 0.22f;
                    SpawnDarkSmokeParticle(headWorldPos, facing, velocity, homunculus);
                    SpawnAdditiveFlameParticle(headWorldPos, facing, velocity, isMoving);
                    if (isMoving)
                    {
                        SpawnDarkSmokeParticle(headWorldPos, facing, velocity, false);
                        SpawnAdditiveFlameParticle(headWorldPos, facing, velocity, true);
                    }
                }
            }

            float drag = dt > 0f ? Mathf.Pow(0.90f, dt * 60f) : 1f;
            for (int i = 0; i < TotalParticleCount; i++)
            {
                SpriteRenderer sr = _particleRenderers[i];
                ref FlameParticle p = ref _particles[i];
                if (!p.Active)
                {
                    sr.enabled = false;
                    continue;
                }

                if (dt > 0f)
                {
                    p.Age += dt;
                    if (p.Age >= p.Lifetime)
                    {
                        p.Active = false;
                        sr.enabled = false;
                        continue;
                    }

                    // Faithful HeroHead.hx _headPartUpdate drag opposite hero velocity + rising buoyancy
                    if (!p.IsHomunculus)
                    {
                        p.Velocity.x += Mathf.Clamp(-velocity.x * 0.35f, -3.0f, 3.0f) * dt;
                        p.Velocity.y += (p.IsAdditive ? 2.4f : 1.55f) * dt;
                    }

                    p.Velocity *= drag;
                    p.WorldPos += p.Velocity * dt;
                    p.RotationDeg += p.AngularVelDeg * dt;
                }

                Vector2 rel = p.WorldPos - headWorldPos;
                if (rel.sqrMagnitude > MaxParticleLagRadius * MaxParticleLagRadius)
                {
                    rel = rel.normalized * MaxParticleLagRadius;
                    p.WorldPos = headWorldPos + rel;
                }

                float t = Mathf.Clamp01(p.Age / p.Lifetime);
                float fadeIn = Mathf.Clamp01(t / 0.16f);
                float fadeOut = 1f - Mathf.Clamp01((t - 0.32f) / 0.68f);
                float flicker = 0.85f + 0.15f * Mathf.Sin((_elapsed * 13f) + p.Phase);
                float alpha = p.BaseAlpha * fadeIn * fadeOut * flicker;
                float scale = Mathf.Lerp(p.StartScale, p.EndScale, t);

                Transform pt = sr.transform;
                pt.localPosition = new Vector3(rel.x, rel.y, 0f);
                pt.localRotation = Quaternion.Euler(0f, 0f, p.RotationDeg);
                pt.localScale = new Vector3(scale, scale * (p.IsAdditive && !p.UseFireSprite ? 1.15f : 1.0f), 1f);
                sr.color = new Color(p.Tint.r, p.Tint.g, p.Tint.b, alpha);
                sr.enabled = alpha > 0.02f;
            }
        }

        private void SpawnDarkSmokeParticle(Vector2 headWorldPos, int facing, Vector2 velocity, bool isHomunculus)
        {
            int idx = _darkCursor;
            _darkCursor = (_darkCursor + 1) % DarkParticlePoolCount;

            SpriteRenderer sr = _particleRenderers[idx];
            if (isHomunculus)
            {
                sr.sprite = PickDirtSprite();
            }
            else
            {
                sr.sprite = NextFloat() < 0.55f ? GetDotWhiteSprite() : GetDotLargeSprite();
            }

            float trailX = Mathf.Clamp(-velocity.x * 0.14f, -1.8f, 1.8f);
            ref FlameParticle p = ref _particles[idx];
            p.Active = true;
            p.IsAdditive = false;
            p.IsHomunculus = isHomunculus;
            p.UseFireSprite = false;

            Vector2 jitter = isHomunculus
                ? new Vector2(NextRange(-0.05f, 0.05f), NextRange(-0.03f, 0.06f))
                : new Vector2(NextRange(-0.11f, 0.11f) - facing * 0.025f, NextRange(-0.04f, 0.11f));

            p.WorldPos = headWorldPos + jitter;
            p.Velocity = isHomunculus
                ? new Vector2(NextRange(-0.08f, 0.08f), NextRange(0.05f, 0.25f))
                : new Vector2(trailX + NextRange(-0.30f, 0.30f), NextRange(0.45f, 1.05f));
            p.Age = 0f;
            p.Lifetime = isHomunculus ? NextRange(0.35f, 0.55f) : NextRange(0.26f, 0.52f);

            bool isLarge = sr.sprite == s_resDotLarge && s_resDotLarge != null;
            p.StartScale = isHomunculus
                ? NextRange(0.55f, 0.85f)
                : (isLarge ? NextRange(0.32f, 0.52f) : NextRange(1.1f, 2.2f));
            p.EndScale = p.StartScale * 0.25f;
            p.BaseAlpha = isHomunculus ? NextRange(0.70f, 0.92f) : NextRange(0.62f, 0.90f);
            p.Phase = NextRange(0f, 6.283185f);
            p.RotationDeg = NextRange(0f, 360f);
            p.AngularVelDeg = NextRange(-45f, 45f);
            p.Tint = isHomunculus ? HomunculusTealColor : _plumeBaseColor;
        }

        private void SpawnAdditiveFlameParticle(Vector2 headWorldPos, int facing, Vector2 velocity, bool isMoving)
        {
            int idx = DarkParticlePoolCount + _additiveCursor;
            _additiveCursor = (_additiveCursor + 1) % AdditiveParticlePoolCount;

            SpriteRenderer sr = _particleRenderers[idx];
            float roll = NextFloat();
            bool useFireRise = roll < 0.34f && s_resFireRise != null && s_resFireRise.Length > 0;
            bool useFireCore = !useFireRise && roll < 0.58f && s_resFireCore != null && s_resFireCore.Length > 0;

            Color tint;
            float startScale;
            if (useFireRise)
            {
                sr.sprite = PickFromArray(s_resFireRise, GetDotWhiteSprite());
                // fxFireRise0..2 already bake Dead Cells crimson-orange-gold ramp; warm tint keeps hues rich.
                tint = Color.Lerp(Color.white, _flameGoldColor, 0.25f);
                startScale = NextRange(0.38f, 0.62f);
            }
            else if (useFireCore)
            {
                sr.sprite = PickFromArray(s_resFireCore, GetDotLargeSprite());
                tint = roll < 0.46f ? CrimsonEyeAuraColor : _flameEmberColor;
                startScale = NextRange(0.24f, 0.40f);
            }
            else
            {
                sr.sprite = GetDotWhiteSprite();
                tint = roll < 0.72f
                    ? CrimsonEyeAuraColor
                    : roll < 0.90f
                        ? _flameEmberColor
                        : _flameGoldColor;
                startScale = NextRange(1.0f, 1.9f);
            }

            float trailX = Mathf.Clamp(-velocity.x * 0.18f, -2.2f, 2.2f);
            ref FlameParticle p = ref _particles[idx];
            p.Active = true;
            p.IsAdditive = true;
            p.IsHomunculus = false;
            p.UseFireSprite = useFireRise || useFireCore;
            p.WorldPos = headWorldPos + new Vector2(
                NextRange(-0.09f, 0.09f) + _eyeDir * 0.03f,
                NextRange(0.02f, 0.14f));
            p.Velocity = new Vector2(
                trailX + NextRange(-0.28f, 0.28f) - facing * (isMoving ? 0.22f : 0.04f),
                NextRange(0.80f, 1.65f));
            p.Age = 0f;
            p.Lifetime = isMoving ? NextRange(0.20f, 0.36f) : NextRange(0.26f, 0.48f);
            p.StartScale = startScale;
            p.EndScale = startScale * 0.22f;
            p.BaseAlpha = NextRange(0.55f, 0.88f);
            p.Phase = NextRange(0f, 6.283185f);
            p.RotationDeg = useFireRise ? NextRange(-18f, 18f) : NextRange(0f, 360f);
            p.AngularVelDeg = useFireRise ? NextRange(-24f, 24f) : NextRange(-60f, 60f);
            p.Tint = tint;
        }

        private void SetCoreRenderersEnabled(bool enabled)
        {
            if (_eyeAuraRenderer != null)
                _eyeAuraRenderer.enabled = enabled;
            if (_eyeSocketRenderer != null)
                _eyeSocketRenderer.enabled = enabled;
            if (_eyeRenderer != null)
                _eyeRenderer.enabled = enabled;
            if (_smokeTrailRenderers != null)
            {
                for (int i = 0; i < _smokeTrailRenderers.Length; i++)
                {
                    if (_smokeTrailRenderers[i] != null)
                        _smokeTrailRenderers[i].enabled = enabled;
                }
            }
            if (_flameTrailRenderers != null)
            {
                for (int i = 0; i < _flameTrailRenderers.Length; i++)
                {
                    if (_flameTrailRenderers[i] != null)
                        _flameTrailRenderers[i].enabled = enabled;
                }
            }
        }

        private void SetRigVisible(bool visible)
        {
            _isVisible = visible;
            SetCoreRenderersEnabled(visible);
            if (_eyeGlintRenderer != null)
                _eyeGlintRenderer.enabled = false;
            if (_motionStreakRenderer != null)
                _motionStreakRenderer.enabled = false;
            if (!visible)
                ClearActiveParticles();
        }

        private void BuildRigIfNeeded()
        {
            if (_rigRoot != null)
                return;

            EnsureSharedAssets();

            Material darkMat = RuntimeSprites.UnlitMaterial;
            Material additiveMat = GetOrCreateHdrAdditiveMaterial() ?? darkMat;
            int defaultLayerId = _visual != null ? _visual.sortingLayerID : 0;

            _rigRoot = new GameObject("FlameHeadRig");
            _rigTransform = _rigRoot.transform;
            _rigTransform.SetParent(transform, false);

            _motionStreakRenderer = CreateChildRenderer("MotionStreak", _rigTransform, GetLineWhiteSprite(), darkMat, defaultLayerId, 1);
            _motionStreakRenderer.enabled = false;

            _smokeTrailRenderers = new SpriteRenderer[SmokeTrailBlobCount];
            for (int i = 0; i < SmokeTrailBlobCount; i++)
            {
                _smokeTrailRenderers[i] = CreateChildRenderer(
                    $"SmokeTrail_{i}",
                    _rigTransform,
                    GetDotLargeSprite(),
                    darkMat,
                    defaultLayerId,
                    1);
                _smokeTrailRenderers[i].enabled = false;
            }

            _flameTrailRenderers = new SpriteRenderer[FlameTrailBlobCount];
            for (int i = 0; i < FlameTrailBlobCount; i++)
            {
                Sprite flameTrailSprite = (s_resFireCore != null && s_resFireCore.Length > 0)
                    ? s_resFireCore[i % s_resFireCore.Length]
                    : GetDotLargeSprite();
                _flameTrailRenderers[i] = CreateChildRenderer(
                    $"FlameTrail_{i}",
                    _rigTransform,
                    flameTrailSprite,
                    additiveMat,
                    defaultLayerId,
                    2);
                _flameTrailRenderers[i].enabled = false;
            }

            _eyeAuraRenderer = CreateChildRenderer("EyeAura", _rigTransform, GetDotLargeSprite(), additiveMat, defaultLayerId, 4);
            _eyeSocketRenderer = CreateChildRenderer("EyeSocket", _rigTransform, GetDotLargeSprite(), darkMat, defaultLayerId, 4);
            _eyeRenderer = CreateChildRenderer("FlameEye", _rigTransform, GetEyeSprite(), darkMat, defaultLayerId, 5);
            _eyeGlintRenderer = CreateChildRenderer("FlameEyeGlint", _rigTransform, GetGlintSprite(), additiveMat, defaultLayerId, 6);
            _eyeGlintRenderer.enabled = false;

            _particleRenderers = new SpriteRenderer[TotalParticleCount];
            for (int i = 0; i < DarkParticlePoolCount; i++)
            {
                _particleRenderers[i] = CreateChildRenderer(
                    $"SmokePuff_{i}",
                    _rigTransform,
                    GetDotWhiteSprite(),
                    darkMat,
                    defaultLayerId,
                    2);
                _particleRenderers[i].enabled = false;
            }

            for (int i = 0; i < AdditiveParticlePoolCount; i++)
            {
                int slot = DarkParticlePoolCount + i;
                _particleRenderers[slot] = CreateChildRenderer(
                    $"FlameEmber_{i}",
                    _rigTransform,
                    GetDotWhiteSprite(),
                    additiveMat,
                    defaultLayerId,
                    3);
                _particleRenderers[slot].enabled = false;
            }

            _lastSortingLayerId = int.MinValue;
            _lastBodySortingOrder = int.MinValue;
        }

        private static SpriteRenderer CreateChildRenderer(
            string childName,
            Transform parent,
            Sprite sprite,
            Material material,
            int sortingLayerId,
            int sortingOrder)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            if (material != null)
                sr.sharedMaterial = material;
            sr.sortingLayerID = sortingLayerId;
            sr.sortingOrder = sortingOrder;
            return sr;
        }

        private Sprite PickDirtSprite()
        {
            return PickFromArray(s_resDirt, GetDotWhiteSprite());
        }

        private Sprite PickFromArray(Sprite[] sprites, Sprite fallback)
        {
            if (sprites == null || sprites.Length == 0)
                return fallback;
            int idx = (int)(NextFloat() * sprites.Length);
            if (idx >= sprites.Length)
                idx = sprites.Length - 1;
            return sprites[idx] != null ? sprites[idx] : fallback;
        }

        private static Sprite GetDotWhiteSprite() => s_resDotWhite != null ? s_resDotWhite : s_fallbackDotSprite;
        private static Sprite GetDotLargeSprite() => s_resDotLarge != null ? s_resDotLarge : s_fallbackSoftBlobSprite;
        private static Sprite GetEyeSprite() => s_resEyeStar != null ? s_resEyeStar : s_fallbackEyeSprite;
        private static Sprite GetGlintSprite() => s_resGoldSpark != null ? s_resGoldSpark : GetEyeSprite();
        private static Sprite GetLineWhiteSprite() => s_resLineWhite != null ? s_resLineWhite : s_fallbackStreakSprite;

        private float NextFloat()
        {
            uint x = _rngState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _rngState = x;
            return (x & 0x00FFFFFFu) / 16777216f;
        }

        private float NextRange(float min, float max) => min + (max - min) * NextFloat();

        private static Material GetOrCreateHdrAdditiveMaterial()
        {
            if (s_hdrAdditiveMat != null)
                return s_hdrAdditiveMat;
            if (s_hdrShaderSearched)
                return null;

            s_hdrShaderSearched = true;
            Shader shader = Shader.Find(EmissiveHdrShaderName);
            if (shader == null)
                return null;

            s_hdrAdditiveMat = new Material(shader)
            {
                name = "PlayerFlameHead_HdrAdditive",
                hideFlags = HideFlags.HideAndDontSave,
            };
            s_hdrAdditiveMat.SetFloat(DstBlendId, 1f);
            s_hdrAdditiveMat.SetColor(EmissionColorId, new Color(1.45f, 1.45f, 1.45f, 1f));
            s_hdrAdditiveMat.SetFloat(PulseSpeedId, 1.65f);
            s_hdrAdditiveMat.SetFloat(PulseAmountId, 0.06f);
            return s_hdrAdditiveMat;
        }

        private static void EnsureSharedAssets()
        {
            if (!s_resourcesLoaded)
            {
                s_resourcesLoaded = true;
                s_resDotWhite = Resources.Load<Sprite>("fxDotWhite");
                s_resDotLarge = Resources.Load<Sprite>("fxDotLarge0");
                s_resEyeStar = Resources.Load<Sprite>("fxSmallStar");
                s_resGoldSpark = Resources.Load<Sprite>("goldSpark");
                s_resLineWhite = Resources.Load<Sprite>("fxLineWhite");
                s_resDirt = LoadSpriteSeries("fxDirt", 4);
                s_resFireRise = LoadSpriteSeries("fxFireRise", 3);
                s_resFireCore = LoadSpriteSeries("fxFireCore", 3);
            }

            if (s_fallbackSoftBlobSprite == null || s_fallbackSoftBlobTex == null)
                (s_fallbackSoftBlobTex, s_fallbackSoftBlobSprite) = CreateSoftBlobFallback();
            if (s_fallbackDotSprite == null || s_fallbackDotTex == null)
                (s_fallbackDotTex, s_fallbackDotSprite) = CreateDotFallback();
            if (s_fallbackEyeSprite == null || s_fallbackEyeTex == null)
                (s_fallbackEyeTex, s_fallbackEyeSprite) = CreateStarEyeFallback();
            if (s_fallbackStreakSprite == null || s_fallbackStreakTex == null)
                (s_fallbackStreakTex, s_fallbackStreakSprite) = CreateStreakFallback();
        }

        private static Sprite[] LoadSpriteSeries(string prefix, int count)
        {
            var loaded = new Sprite[count];
            int valid = 0;
            for (int i = 0; i < count; i++)
            {
                Sprite s = Resources.Load<Sprite>(prefix + i);
                if (s != null)
                {
                    loaded[valid] = s;
                    valid++;
                }
            }

            if (valid == 0)
                return null;
            if (valid == count)
                return loaded;

            var trimmed = new Sprite[valid];
            Array.Copy(loaded, trimmed, valid);
            return trimmed;
        }

        private static (Texture2D, Sprite) CreateSoftBlobFallback()
        {
            const int size = 18;
            var pixels = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            float r = size * 0.44f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - c) / r;
                    float dy = (y - c) / r;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d <= 1f)
                    {
                        float falloff = Mathf.SmoothStep(1f, 0f, d);
                        byte a = (byte)Mathf.RoundToInt(falloff * 255f);
                        pixels[y * size + x] = new Color32(255, 255, 255, a);
                    }
                }
            }

            return BuildPixelSprite("PlayerFlameHead_FallbackBlob", size, size, pixels, new Vector2(0.5f, 0.5f));
        }

        private static (Texture2D, Sprite) CreateDotFallback()
        {
            const int size = 5;
            var pixels = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(c, c));
                    if (d <= 2.2f)
                    {
                        byte a = d <= 1.2f ? (byte)255 : (byte)150;
                        pixels[y * size + x] = new Color32(255, 255, 255, a);
                    }
                }
            }

            return BuildPixelSprite("PlayerFlameHead_FallbackDot", size, size, pixels, new Vector2(0.5f, 0.5f));
        }

        private static (Texture2D, Sprite) CreateStarEyeFallback()
        {
            // Horizontal star matching fxSmallStar (17x9) so 90-degree rotation yields crisp vertical-tapered eye.
            const int w = 13;
            const int h = 7;
            var pixels = new Color32[w * h];
            int cx = w / 2;
            int cy = h / 2;

            for (int x = 0; x < w; x++)
            {
                float fx = 1f - Mathf.Abs(x - cx) / (float)(cx + 1);
                byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(fx * 1.2f) * 255f);
                pixels[cy * w + x] = new Color32(255, 255, 255, a);
            }

            for (int y = 0; y < h; y++)
            {
                float fy = 1f - Mathf.Abs(y - cy) / (float)(cy + 1);
                byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(fy * 1.2f) * 255f);
                pixels[y * w + cx] = new Color32(255, 255, 255, a);
            }

            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                    pixels[(cy + dy) * w + (cx + dx)] = new Color32(255, 255, 255, 255);
            }

            return BuildPixelSprite("PlayerFlameHead_FallbackEye", w, h, pixels, new Vector2(0.5f, 0.5f));
        }

        private static (Texture2D, Sprite) CreateStreakFallback()
        {
            const int w = 16;
            const int h = 5;
            var pixels = new Color32[w * h];
            float cy = (h - 1) * 0.5f;
            for (int y = 0; y < h; y++)
            {
                float fy = 1f - Mathf.Abs(y - cy) / (cy + 0.5f);
                for (int x = 0; x < w; x++)
                {
                    float fx = Mathf.Sin((x + 0.5f) / w * Mathf.PI);
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(fx * fy) * 255f);
                    pixels[y * w + x] = new Color32(255, 255, 255, a);
                }
            }

            return BuildPixelSprite("PlayerFlameHead_FallbackStreak", w, h, pixels, new Vector2(0.5f, 0.5f));
        }

        private static (Texture2D, Sprite) BuildPixelSprite(string baseName, int w, int h, Color32[] pixels, Vector2 pivot)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false)
            {
                name = baseName + "_Tex",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            tex.SetPixels32(pixels);
            tex.Apply(false, true);

            var sprite = Sprite.Create(tex, new Rect(0f, 0f, w, h), pivot, SpritePpu);
            sprite.name = baseName + "_Sprite";
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return (tex, sprite);
        }
    }
}
