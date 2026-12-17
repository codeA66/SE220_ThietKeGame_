using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Player.StateMachine;
using DeadCells.Player.StateMachine.States;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.Player
{
    /// <summary>
    /// Persistent Beheaded flame-head, glowing golden pixel eye, periodic eye-glint, and subtle
    /// visual foot-lift mirroring Dead Cells' BeheadedHead.hx.
    /// Zero per-frame heap allocations; never mutates BoxCollider2D, Rigidbody2D, or PlayerMovementConfig.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerFlameHead : MonoBehaviour
    {
        private const string EmissiveHdrShaderName = "DeadCells/EmissiveHdr2D";
        private const string ActorsSortingLayerName = "Actors";
        private const string VfxSortingLayerName = "VFX";
        private const float SpritePpu = 32f;

        private const int DarkPlumePoolCount = 6;
        private const int AdditiveWispPoolCount = 10;
        private const int TotalParticleCount = DarkPlumePoolCount + AdditiveWispPoolCount;
        private const float EmitIntervalIdle = 0.055f;
        private const float EmitIntervalMoving = 0.036f;
        private const float EyeGlintDuration = 0.24f;
        private const float EyeGlintMinCooldown = 3.0f;
        private const float EyeGlintMaxCooldown = 12.0f;

        private static readonly int DstBlendId = Shader.PropertyToID("_DstBlend");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int PulseSpeedId = Shader.PropertyToID("_PulseSpeed");
        private static readonly int PulseAmountId = Shader.PropertyToID("_PulseAmount");

        private struct FlameParticle
        {
            public bool Active;
            public bool IsAdditive;
            public Vector2 LocalPos;
            public Vector2 Velocity;
            public float Age;
            public float Lifetime;
            public float StartScale;
            public float EndScale;
            public float BaseAlpha;
            public float Phase;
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

        [Header("Neck Anchor & Palette")]
        [SerializeField] private Vector2 _standingNeckOffset = new Vector2(0.05f, 1.38f);
        [SerializeField] private Vector2 _crouchNeckOffset = new Vector2(0.11f, 0.94f);
        [SerializeField] private Color _plumeBaseColor = new Color(0.16f, 0.07f, 0.16f, 0.98f);
        [SerializeField] private Color _flameCoreColor = new Color(0.22f, 0.92f, 0.86f, 1.0f);
        [SerializeField] private Color _flameGoldColor = new Color(1.0f, 0.32f, 0.10f, 1.0f);
        [SerializeField] private Color _flameEmberColor = new Color(0.84f, 0.12f, 0.24f, 1.0f);
        [SerializeField] private Color _eyeColor = new Color(1.0f, 0.745f, 0.0f, 1.0f);

        private PlayerContext _context;
        private GroundedContactShadow2D _contactShadow;

        private GameObject _rigRoot;
        private Transform _rigTransform;
        private SpriteRenderer _corePlumeRenderer;
        private SpriteRenderer _eyeRenderer;
        private SpriteRenderer _eyeGlintRenderer;
        private SpriteRenderer[] _particleRenderers;
        private readonly FlameParticle[] _particles = new FlameParticle[TotalParticleCount];

        private Vector3 _visualBaseLocalPos;
        private bool _hasCapturedVisualBase;
        private bool _isVisible;
        private float _elapsed;
        private float _emitTimer;
        private float _nextGlintAt;
        private float _glintElapsed = -1f;
        private int _darkCursor;
        private int _additiveCursor;
        private uint _rngState = 0x5EEDBEEFu;

        private static Texture2D s_plumeTex;
        private static Sprite s_plumeSprite;
        private static Texture2D s_wispTex;
        private static Sprite s_wispSprite;
        private static Texture2D s_eyeTex;
        private static Sprite s_eyeSprite;
        private static Texture2D s_glintTex;
        private static Sprite s_glintSprite;
        private static Material s_hdrAdditiveMat;
        private static bool s_hdrShaderSearched;

        public float VisualFootLiftY => _visualFootLiftY;
        public bool IsFlameVisible => _isVisible;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            DestroyStatic(s_plumeSprite);
            DestroyStatic(s_plumeTex);
            DestroyStatic(s_wispSprite);
            DestroyStatic(s_wispTex);
            DestroyStatic(s_eyeSprite);
            DestroyStatic(s_eyeTex);
            DestroyStatic(s_glintSprite);
            DestroyStatic(s_glintTex);
            DestroyStatic(s_hdrAdditiveMat);

            s_plumeSprite = null;
            s_plumeTex = null;
            s_wispSprite = null;
            s_wispTex = null;
            s_eyeSprite = null;
            s_eyeTex = null;
            s_glintSprite = null;
            s_glintTex = null;
            s_hdrAdditiveMat = null;
            s_hdrShaderSearched = false;
        }

        private static void DestroyStatic(Object obj)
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

            float dt = MenuPauseState.IsPaused ? 0f : Time.deltaTime;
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
                _corePlumeRenderer = null;
                _eyeRenderer = null;
                _eyeGlintRenderer = null;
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
                if (string.Equals(candidate.gameObject.name, "PerfectDodgeGhost", System.StringComparison.Ordinal) ||
                    string.Equals(candidate.gameObject.name, "ContactShadow", System.StringComparison.Ordinal))
                    continue;

                _visual = candidate;
                return;
            }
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

        private bool ShouldShowFlameHead()
        {
            if (_visual == null || !_visual.enabled || !_visual.gameObject.activeInHierarchy)
                return false;
            if (_health != null && !_health.IsAlive)
                return false;
            if (_spawnHead != null && _spawnHead.Renderer != null && _spawnHead.Renderer.enabled)
                return false;

            IPlayerState currentState = _controller != null ? _controller.CurrentState : null;
            if (currentState is PlayerSpawnState ||
                currentState is PlayerRollState ||
                currentState is PlayerChokeState ||
                currentState is PlayerDeadState)
                return false;

            return true;
        }

        private void RefreshRig(float dt)
        {
            BuildRigIfNeeded();
            if (_rigTransform == null)
                return;

            if (!ShouldShowFlameHead())
            {
                if (_isVisible)
                    SetRigVisible(false);
                return;
            }

            bool justAppeared = !_isVisible;
            if (justAppeared)
            {
                _isVisible = true;
                _corePlumeRenderer.enabled = true;
                _eyeRenderer.enabled = true;
                _emitTimer = 0f;
            }

            int facing = ResolveFacing();
            Vector2 velocity = _context != null ? _context.Velocity : Vector2.zero;
            bool grounded = _context == null || _context.IsGrounded;
            bool crouching = IsCrouching();

            Vector2 neckAnchor = ComputeNeckAnchor(facing, velocity, grounded, crouching);
            _rigTransform.localPosition = new Vector3(neckAnchor.x, neckAnchor.y, 0f);

            if (dt > 0f)
                _elapsed += dt;

            // Gentle WCAG-safe breathing pulse (< 2 Hz) on the backlit Beheaded flame crown core.
            float breathe = 0.5f + 0.5f * Mathf.Sin(_elapsed * 1.75f * Mathf.PI * 2f);
            float coreScaleX = Mathf.Lerp(0.95f, 1.08f, breathe);
            float coreScaleY = Mathf.Lerp(0.98f, 1.14f, 1f - breathe);
            _corePlumeRenderer.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            _corePlumeRenderer.transform.localScale = new Vector3(coreScaleX, coreScaleY, 1f);
            _corePlumeRenderer.color = Color.white;
            _corePlumeRenderer.flipX = facing < 0;

            // Crisp dark-socketed #FFBE00 Beheaded pixel eye tracking facing direction cleanly above flame wisps.
            float eyeOffsetX = 0.09f * facing;
            float eyeOffsetY = 0.14f + (breathe - 0.5f) * 0.015f;
            _eyeRenderer.transform.localPosition = new Vector3(eyeOffsetX, eyeOffsetY, 0f);
            _eyeRenderer.flipX = facing < 0;
            _eyeRenderer.color = _eyeColor;

            UpdateEyeGlint(dt, eyeOffsetX, eyeOffsetY, facing);
            UpdateFlameParticles(dt, justAppeared, facing, velocity);
        }

        private int ResolveFacing()
        {
            if (_context != null)
                return _context.FacingDirection >= 0 ? 1 : -1;
            if (_visual != null)
                return _visual.flipX ? -1 : 1;
            return 1;
        }

        private bool IsCrouching()
        {
            IPlayerState state = _controller != null ? _controller.CurrentState : null;
            if (state is PlayerCrouchState)
                return true;
            return _context != null && _context.IsGrounded && _context.IsCrouchHeld;
        }

        private Vector2 ComputeNeckAnchor(int facing, Vector2 velocity, bool grounded, bool crouching)
        {
            Vector2 baseOffset = crouching ? _crouchNeckOffset : _standingNeckOffset;
            float x = baseOffset.x * facing;
            float y = baseOffset.y + _visualFootLiftY;

            float absVx = Mathf.Abs(velocity.x);
            if (!crouching && grounded && absVx > 0.5f)
            {
                x += 0.07f * facing;
                y += Mathf.Abs(Mathf.Sin(_elapsed * 13f)) * 0.045f;
            }
            else if (!grounded)
            {
                y += Mathf.Clamp(-velocity.y * 0.008f, -0.07f, 0.07f);
            }

            return new Vector2(x, y);
        }

        private void UpdateEyeGlint(float dt, float eyeOffsetX, float eyeOffsetY, int facing)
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

            if (_glintElapsed < 0f)
            {
                _eyeGlintRenderer.enabled = false;
                return;
            }

            float k = Mathf.Clamp01(_glintElapsed / EyeGlintDuration);
            float open = Mathf.Sin(k * Mathf.PI);
            _eyeGlintRenderer.enabled = open > 0.04f;
            _eyeGlintRenderer.transform.localPosition = new Vector3(eyeOffsetX, eyeOffsetY, 0f);
            _eyeGlintRenderer.transform.localScale = Vector3.one * (0.45f + 0.85f * open);
            _eyeGlintRenderer.flipX = facing < 0;
            Color glintBase = Color.Lerp(_eyeColor, Color.white, 0.55f);
            _eyeGlintRenderer.color = new Color(glintBase.r, glintBase.g, glintBase.b, open);
        }

        private void UpdateFlameParticles(float dt, bool seedBurst, int facing, Vector2 velocity)
        {
            bool moving = velocity.sqrMagnitude > 0.25f;
            if (seedBurst)
            {
                for (int s = 0; s < 3; s++)
                {
                    SpawnDarkPlumeParticle(facing, velocity);
                    SpawnAdditiveFlameParticle(facing, velocity);
                }
                // Pre-age initial burst slightly so first rendered frame already displays a full rising flame crown.
                for (int i = 0; i < TotalParticleCount; i++)
                {
                    if (_particles[i].Active)
                    {
                        float seedAge = _particles[i].Lifetime * NextRange(0.12f, 0.45f);
                        _particles[i].Age = seedAge;
                        _particles[i].LocalPos += _particles[i].Velocity * (seedAge * 0.65f);
                    }
                }
            }

            if (dt > 0f)
            {
                float interval = moving ? EmitIntervalMoving : EmitIntervalIdle;
                _emitTimer += dt;
                int emitGuard = 0;
                while (_emitTimer >= interval && emitGuard < 3)
                {
                    _emitTimer -= interval;
                    emitGuard++;
                    SpawnDarkPlumeParticle(facing, velocity);
                    SpawnAdditiveFlameParticle(facing, velocity);
                    if (moving)
                        SpawnAdditiveFlameParticle(facing, velocity);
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

                    p.Velocity.y += (p.IsAdditive ? 2.6f : 1.7f) * dt;
                    p.Velocity *= drag;
                    p.LocalPos += p.Velocity * dt;
                }

                float t = Mathf.Clamp01(p.Age / p.Lifetime);
                float fadeIn = Mathf.Clamp01(t / 0.16f);
                float fadeOut = 1f - Mathf.Clamp01((t - 0.35f) / 0.65f);
                float flicker = 0.84f + 0.16f * Mathf.Sin((_elapsed * 14f) + p.Phase);
                float alpha = p.BaseAlpha * fadeIn * fadeOut * flicker;
                float scale = Mathf.Lerp(p.StartScale, p.EndScale, t);

                Transform pt = sr.transform;
                pt.localPosition = new Vector3(p.LocalPos.x, p.LocalPos.y, 0f);
                pt.localScale = new Vector3(scale, scale * (p.IsAdditive ? 1.25f : 1.0f), 1f);
                sr.color = new Color(p.Tint.r, p.Tint.g, p.Tint.b, alpha);
                sr.enabled = alpha > 0.02f;
            }
        }

        private void SpawnDarkPlumeParticle(int facing, Vector2 velocity)
        {
            int idx = _darkCursor;
            _darkCursor = (_darkCursor + 1) % DarkPlumePoolCount;

            float trailX = Mathf.Clamp(-velocity.x * 0.14f, -1.6f, 1.6f);
            ref FlameParticle p = ref _particles[idx];
            p.Active = true;
            p.IsAdditive = false;
            p.LocalPos = new Vector2(NextRange(-0.10f, 0.10f) - facing * 0.02f, NextRange(0.0f, 0.12f));
            p.Velocity = new Vector2(trailX + NextRange(-0.28f, 0.28f), NextRange(0.55f, 1.15f));
            p.Age = 0f;
            p.Lifetime = NextRange(0.28f, 0.48f);
            p.StartScale = NextRange(0.75f, 1.15f);
            p.EndScale = 0.22f;
            p.BaseAlpha = NextRange(0.72f, 0.92f);
            p.Phase = NextRange(0f, 6.283185f);
            p.Tint = _plumeBaseColor;
        }

        private void SpawnAdditiveFlameParticle(int facing, Vector2 velocity)
        {
            int idx = DarkPlumePoolCount + _additiveCursor;
            _additiveCursor = (_additiveCursor + 1) % AdditiveWispPoolCount;

            float trailX = Mathf.Clamp(-velocity.x * 0.18f, -2.0f, 2.0f);
            float roll = NextFloat();
            Color tint = roll < 0.24f
                ? _flameCoreColor
                : roll < 0.72f
                    ? _flameGoldColor
                    : _flameEmberColor;

            ref FlameParticle p = ref _particles[idx];
            p.Active = true;
            p.IsAdditive = true;
            p.LocalPos = new Vector2(NextRange(-0.11f, 0.11f) - facing * 0.02f, NextRange(0.10f, 0.24f));
            p.Velocity = new Vector2(trailX + NextRange(-0.32f, 0.32f), NextRange(1.05f, 2.05f));
            p.Age = 0f;
            p.Lifetime = NextRange(0.28f, 0.52f);
            p.StartScale = NextRange(0.75f, 1.25f);
            p.EndScale = 0.22f;
            p.BaseAlpha = NextRange(0.72f, 0.96f);
            p.Phase = NextRange(0f, 6.283185f);
            p.Tint = tint;
        }

        private void SetRigVisible(bool visible)
        {
            _isVisible = visible;
            if (_corePlumeRenderer != null)
                _corePlumeRenderer.enabled = visible;
            if (_eyeRenderer != null)
                _eyeRenderer.enabled = visible;
            if (_eyeGlintRenderer != null)
                _eyeGlintRenderer.enabled = false;
            if (_particleRenderers != null)
            {
                for (int i = 0; i < _particleRenderers.Length; i++)
                {
                    _particles[i].Active = false;
                    if (_particleRenderers[i] != null)
                        _particleRenderers[i].enabled = false;
                }
            }
        }

        private void BuildRigIfNeeded()
        {
            if (_rigRoot != null)
                return;

            EnsureSharedAssets();

            int actorsLayerId = SortingLayer.NameToID(ActorsSortingLayerName);
            int vfxLayerId = SortingLayer.NameToID(VfxSortingLayerName);
            Material darkMat = RuntimeSprites.UnlitMaterial;
            Material additiveMat = GetOrCreateHdrAdditiveMaterial() ?? darkMat;

            _rigRoot = new GameObject("FlameHeadRig");
            _rigTransform = _rigRoot.transform;
            _rigTransform.SetParent(transform, false);

            _corePlumeRenderer = CreateChildRenderer("FlameCore", _rigTransform, s_plumeSprite, darkMat, actorsLayerId, 2);
            _eyeRenderer = CreateChildRenderer("FlameEye", _rigTransform, s_eyeSprite, darkMat, vfxLayerId, 3);
            _eyeGlintRenderer = CreateChildRenderer("FlameEyeGlint", _rigTransform, s_glintSprite, additiveMat, vfxLayerId, 4);
            _eyeGlintRenderer.enabled = false;

            _particleRenderers = new SpriteRenderer[TotalParticleCount];
            for (int i = 0; i < DarkPlumePoolCount; i++)
            {
                _particleRenderers[i] = CreateChildRenderer(
                    $"PlumeWisp_{i}",
                    _rigTransform,
                    s_wispSprite,
                    darkMat,
                    actorsLayerId,
                    1);
                _particleRenderers[i].enabled = false;
            }

            for (int i = 0; i < AdditiveWispPoolCount; i++)
            {
                int slot = DarkPlumePoolCount + i;
                _particleRenderers[slot] = CreateChildRenderer(
                    $"FlameWisp_{i}",
                    _rigTransform,
                    s_wispSprite,
                    additiveMat,
                    vfxLayerId,
                    1);
                _particleRenderers[slot].enabled = false;
            }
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
            if (sortingLayerId != 0)
                sr.sortingLayerID = sortingLayerId;
            sr.sortingOrder = sortingOrder;
            return sr;
        }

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
            s_hdrAdditiveMat.SetColor(EmissionColorId, new Color(1.55f, 1.55f, 1.55f, 1f));
            s_hdrAdditiveMat.SetFloat(PulseSpeedId, 1.8f);
            s_hdrAdditiveMat.SetFloat(PulseAmountId, 0.08f);
            return s_hdrAdditiveMat;
        }

        private static void EnsureSharedAssets()
        {
            if (s_plumeSprite == null || s_plumeTex == null)
                (s_plumeTex, s_plumeSprite) = CreatePlumeCoreSprite();
            if (s_wispSprite == null || s_wispTex == null)
                (s_wispTex, s_wispSprite) = CreateFlameWispSprite();
            if (s_eyeSprite == null || s_eyeTex == null)
                (s_eyeTex, s_eyeSprite) = CreateEyeSprite();
            if (s_glintSprite == null || s_glintTex == null)
                (s_glintTex, s_glintSprite) = CreateEyeGlintSprite();
        }

        private static (Texture2D, Sprite) CreatePlumeCoreSprite()
        {
            const int w = 20;
            const int h = 24;
            var pixels = new Color32[w * h];
            float cx = (w - 1) * 0.5f;
            float cy = 7.5f;

            // Backlit Beheaded flame crown: deep obsidian-plum interior framed by vivid crimson-ember & cyan-teal lower rim
            // so the head silhouette reads unmistakably against both pitch-dark dungeon masonry and bright glass pods.
            Color32 darkCore = new Color32(28, 12, 34, 250);
            Color32 midCrimson = new Color32(196, 36, 52, 245);
            Color32 outerEmber = new Color32(255, 92, 34, 245);
            Color32 coolBaseRim = new Color32(58, 226, 212, 225);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float sway = y > cy ? Mathf.Sin((y - cy) * 0.45f) * 1.15f : 0f;
                    float dx = (x - (cx + sway)) / 7.4f;
                    float dy = (y - cy) / (y >= cy ? 14.5f : 6.5f);
                    float pinch = y > cy ? 1f + ((y - cy) / 15f) * 0.95f : 1f;
                    float dist = Mathf.Sqrt(dx * dx * pinch * pinch + dy * dy);
                    if (dist <= 1f)
                    {
                        Color32 col;
                        if (dist < 0.58f && y < 14)
                            col = darkCore;
                        else if (dist < 0.80f)
                            col = midCrimson;
                        else
                            col = y < 8 ? coolBaseRim : outerEmber;

                        if (dist > 0.90f)
                            col.a = 180;
                        pixels[y * w + x] = col;
                    }
                }
            }

            return BuildPixelSprite("PlayerFlameHead_Core", w, h, pixels, new Vector2(0.5f, 0.26f));
        }

        private static (Texture2D, Sprite) CreateFlameWispSprite()
        {
            const int w = 10;
            const int h = 14;
            var pixels = new Color32[w * h];
            float cx = (w - 1) * 0.5f;
            float cy = 4.5f;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = (x - cx) / 3.8f;
                    float dy = (y - cy) / (y >= cy ? 8.2f : 4.0f);
                    float pinch = y > cy ? 1f + ((y - cy) / 8.5f) * 0.9f : 1f;
                    float dist = Mathf.Sqrt(dx * dx * pinch * pinch + dy * dy);
                    if (dist <= 1f)
                    {
                        byte alpha = dist < 0.65f ? (byte)255 : (byte)165;
                        pixels[y * w + x] = new Color32(255, 255, 255, alpha);
                    }
                }
            }

            return BuildPixelSprite("PlayerFlameHead_Wisp", w, h, pixels, new Vector2(0.5f, 0.30f));
        }

        private static (Texture2D, Sprite) CreateEyeSprite()
        {
            const int size = 6;
            var pixels = new Color32[size * size];
            Color32 darkSocket = new Color32(12, 10, 18, 255);
            Color32 eyeCore = new Color32(240, 240, 240, 255);
            Color32 whiteHot = new Color32(255, 255, 255, 255);

            // 1-px dark socket border framing a white-core 3x2 Beheaded eye tinted at runtime by _eyeColor.
            for (int y = 1; y <= 4; y++)
            {
                for (int x = 0; x <= 5; x++)
                {
                    bool corner = (x == 0 || x == 5) && (y == 1 || y == 4);
                    if (!corner)
                        pixels[y * size + x] = darkSocket;
                }
            }

            pixels[2 * size + 1] = eyeCore;
            pixels[2 * size + 2] = eyeCore;
            pixels[2 * size + 3] = eyeCore;
            pixels[2 * size + 4] = eyeCore;
            pixels[3 * size + 2] = whiteHot;
            pixels[3 * size + 3] = eyeCore;

            return BuildPixelSprite("PlayerFlameHead_Eye", size, size, pixels, new Vector2(0.5f, 0.5f));
        }

        private static (Texture2D, Sprite) CreateEyeGlintSprite()
        {
            const int size = 13;
            const int c = size / 2;
            var pixels = new Color32[size * size];

            for (int i = -c; i <= c; i++)
            {
                float falloff = 1f - Mathf.Abs(i) / (float)(c + 1);
                byte alpha = (byte)Mathf.RoundToInt(Mathf.Clamp01(falloff * 1.15f) * 255f);
                pixels[c * size + (c + i)] = new Color32(255, 255, 255, alpha);
                pixels[(c + i) * size + c] = new Color32(255, 255, 255, alpha);
            }

            // Tight 3x3 hot center diamond.
            Color32 centerGlow = new Color32(255, 255, 255, 220);
            pixels[(c - 1) * size + (c - 1)] = centerGlow;
            pixels[(c - 1) * size + (c + 1)] = centerGlow;
            pixels[(c + 1) * size + (c - 1)] = centerGlow;
            pixels[(c + 1) * size + (c + 1)] = centerGlow;

            return BuildPixelSprite("PlayerFlameHead_Glint", size, size, pixels, new Vector2(0.5f, 0.5f));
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
