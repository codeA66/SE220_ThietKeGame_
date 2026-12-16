using System;
using System.Collections.Generic;
using DeadCells.Combat;
using UnityEngine;

namespace DeadCells.BossDeath
{
    public enum EclipseBladeVisualStyle
    {
        PlasmaCrescent = 0,
        GroundShockwave = 1
    }

    /// <summary>
    /// Prewarmed linear plasma blade, guillotine shockwave, or Stage 2B return voltage ribbon.
    /// Guarantees zero pooled TrailRenderer laser smears by snapping position and clearing trails
    /// strictly before GameObject activation and during deactivation.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EclipseBladeProjectile : MonoBehaviour, IPooledBossSubEntity
    {
        public const float FrameRateFps = 20f;
        public const float FrameDurationSeconds = 1f / FrameRateFps;
        public const float PlayerHitStopSeconds = 0.040f;

        private static readonly Color CrescentFallbackTint = new Color(1.00f, 0.90f, 0.72f, 1.0f);
        private static readonly Color ShockwaveFallbackTint = new Color(1.00f, 0.72f, 0.42f, 1.0f);
        private static readonly Color ReturnBladeTint = new Color(1.00f, 0.48f, 0.32f, 1.0f);

        [SerializeField] private BoxCollider2D _hitboxCollider;
        [SerializeField] private SpriteRenderer _spriteRenderer;
        [SerializeField] private TrailRenderer _trailRenderer;

        private readonly Collider2D[] _hitScratch = new Collider2D[8];
        private readonly HashSet<Health> _hitDedup = new HashSet<Health>(8);

        private BossSubEntityPools _pools;
        private BossDeathPhase2Data _data;
        private HitStop _hitStop;
        private Action<float> _triggerHitStop;
        private Material _fxAlphaMaterial;
        private Material _darkBackingMaterial;
        private Material _lightningArcMaterial;
        private EclipseBladeVisualStyle _visualStyle;
        private float _travelAngleDeg;
        private float _animElapsed;
        private int _currentFrameIndex = -1;

        private Action<EclipseBladeProjectile> _poolRelease;
        private Action<Health, DamageInfo> _onHitTarget;
        private Action<EclipseBladeProjectile, Vector2> _onWallHit;
        private LayerMask _targetMask;
        private ContactFilter2D _contactFilter;

        private Vector2 _position;
        private Vector2 _velocity;
        private Vector2 _hitboxSize = new Vector2(1.8f, 0.9f);
        private float _remainingLifetime;
        private int _damage = 22;
        private bool _hasArenaXBounds;
        private float _arenaLeftX;
        private float _arenaRightX;
        private bool _isActiveInPool;
        private bool _isReturning;
        private CrossReturnWire _returnWire;
        private uint? _wireLease;

        public bool AutoTickInUnityLifecycle { get; set; }
        public bool IsActiveInPool => _isActiveInPool;
        internal uint LeaseId { get; private set; }
        public Vector2 Position => _position;
        public Vector2 Velocity => _velocity;
        public float TravelAngleDeg => _travelAngleDeg;
        public Vector2 HitboxSize => _hitboxSize;
        public SpriteRenderer SpriteRenderer => _spriteRenderer;
        public TrailRenderer TrailRenderer => _trailRenderer;
        public int TrailClearCount { get; private set; }
        public Vector3 PositionAtLastPreEnableClear { get; private set; }

        private void Awake()
        {
            EnsureComponents();
        }

        private void OnDisable()
        {
            ClearTrail();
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

        public void SetPoolRelease(Action<EclipseBladeProjectile> poolRelease)
        {
            _poolRelease = poolRelease;
        }

        internal void SetPoolsPresentation(BossSubEntityPools pools)
        {
            _pools = pools;
        }

        internal void ConfigureVfxServices(
            BossDeathPhase2Data data,
            HitStop hitStop,
            Action<float> triggerHitStop,
            Material fxAlphaMaterial,
            Material darkBackingMaterial,
            Material lightningArcMaterial)
        {
            _data = data;
            _hitStop = hitStop;
            _triggerHitStop = triggerHitStop;
            if (fxAlphaMaterial != null) _fxAlphaMaterial = fxAlphaMaterial;
            if (darkBackingMaterial != null) _darkBackingMaterial = darkBackingMaterial;
            if (lightningArcMaterial != null) _lightningArcMaterial = lightningArcMaterial;

            if (_spriteRenderer != null && _fxAlphaMaterial != null)
            {
                _spriteRenderer.sharedMaterial = _fxAlphaMaterial;
            }

            _returnWire?.ApplyMaterials(_darkBackingMaterial, _lightningArcMaterial);
        }

        public void SetVisualVariant(EclipseBladeVisualStyle style)
        {
            _visualStyle = style;
            _animElapsed = 0f;
            _currentFrameIndex = -1;
            if (_isActiveInPool && !_wireLease.HasValue)
            {
                ApplyOutboundSpriteFrame(forceApply: true);
            }
        }

        public void Activate(
            Vector2 origin,
            Vector2 velocity,
            Vector2 hitboxSize,
            float lifetimeSeconds,
            int damage,
            LayerMask targetMask,
            Action<Health, DamageInfo> onHitTarget = null,
            bool clampToArenaXBounds = false,
            float arenaLeftX = -12.75f,
            float arenaRightX = 12.75f,
            Action<EclipseBladeProjectile, Vector2> onWallHit = null)
        {
            EnsureComponents();

            EndReturnWire();
            LeaseId++;
            _isReturning = false;
            _visualStyle = EclipseBladeVisualStyle.PlasmaCrescent;
            _position = origin;
            _velocity = velocity;
            _travelAngleDeg = _velocity.sqrMagnitude > 1e-4f
                ? Mathf.Atan2(_velocity.y, _velocity.x) * Mathf.Rad2Deg
                : 0f;
            _animElapsed = 0f;
            _currentFrameIndex = -1;
            _hitboxSize = new Vector2(Mathf.Max(0.2f, hitboxSize.x), Mathf.Max(0.2f, hitboxSize.y));
            _remainingLifetime = Mathf.Max(0.02f, lifetimeSeconds);
            _damage = Mathf.Max(1, damage);
            _onHitTarget = onHitTarget;
            _hasArenaXBounds = clampToArenaXBounds;
            _arenaLeftX = Mathf.Min(arenaLeftX, arenaRightX);
            _arenaRightX = Mathf.Max(arenaLeftX, arenaRightX);
            _onWallHit = onWallHit;
            _hitDedup.Clear();

            _targetMask = targetMask.value != 0 ? targetMask : (1 << 7);
            _contactFilter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = _targetMask,
                useTriggers = true
            };

            if (_hitboxCollider != null)
            {
                _hitboxCollider.size = _hitboxSize;
                _hitboxCollider.isTrigger = true;
                _hitboxCollider.enabled = true;
            }

            if (_spriteRenderer != null)
            {
                if (_fxAlphaMaterial != null)
                {
                    _spriteRenderer.sharedMaterial = _fxAlphaMaterial;
                }

                _spriteRenderer.flipX = false;
                _spriteRenderer.flipY = _velocity.x < 0f;
                _spriteRenderer.enabled = true;
            }

            if (_trailRenderer != null)
            {
                _trailRenderer.emitting = false;
                _trailRenderer.time = 0.085f;
                _trailRenderer.startWidth = Mathf.Clamp(_hitboxSize.y * 0.24f, 0.12f, 0.26f);
                _trailRenderer.endWidth = 0.01f;
            }

            ApplyOutboundSpriteFrame(forceApply: true);

            // Snap transform & travel rotation BEFORE clearing trail and enabling GameObject to eliminate pooled smears.
            transform.SetPositionAndRotation(
                new Vector3(_position.x, _position.y, transform.position.z),
                Quaternion.Euler(0f, 0f, _travelAngleDeg));
            ClearTrail();

            _isActiveInPool = true;
            if (!gameObject.activeSelf)
            {
                gameObject.SetActive(true);
            }

            ClearTrail();
            if (_trailRenderer != null)
            {
                _trailRenderer.emitting = true;
            }
        }

        internal void PrewarmReturnWire(SpriteRenderer style, Material darkBackingMaterial = null, Material lightningArcMaterial = null)
        {
            _returnWire = new CrossReturnWire(transform, style, false, darkBackingMaterial, lightningArcMaterial);
        }

        // Explicit opt-in after Activate: tint the returning crescent blade hot crimson-gold without jagged tripwires.
        internal void ShowReturnWire()
        {
            if (!_isActiveInPool || _wireLease.HasValue) return;
            _wireLease = LeaseId;
            _returnWire?.Hide();
            if (_spriteRenderer != null)
            {
                _spriteRenderer.color = ReturnBladeTint;
            }

            if (_trailRenderer != null)
            {
                _trailRenderer.startWidth = Mathf.Clamp(_hitboxSize.y * 0.34f, 0.16f, 0.30f);
            }
        }

        private void EndReturnWire()
        {
            if (!_wireLease.HasValue) return;
            _wireLease = null;
            _returnWire?.Hide();
            if (_spriteRenderer != null)
            {
                _spriteRenderer.color = Color.white;
            }
        }

        public void Tick(float dt)
        {
            if (!_isActiveInPool || _isReturning || dt <= 0f)
            {
                return;
            }

            _position += _velocity * dt;
            transform.position = new Vector3(_position.x, _position.y, transform.position.z);

            _animElapsed += dt;
            ApplyOutboundSpriteFrame(forceApply: false);

            EvaluateOverlapHit();

            if (_hasArenaXBounds && (_position.x <= _arenaLeftX || _position.x >= _arenaRightX))
            {
                _position.x = Mathf.Clamp(_position.x, _arenaLeftX, _arenaRightX);
                Vector2 hitPoint = _position;
                bool wasReturnWire = _wireLease == LeaseId;
                float inwardDirX = _position.x >= (_arenaLeftX + _arenaRightX) * 0.5f ? -1f : 1f;
                Action<EclipseBladeProjectile, Vector2> wallCb = _onWallHit;
                uint lease = LeaseId;
                ReturnToPool();
                if (!wasReturnWire)
                {
                    _pools?.BurstVfx?.PlayWallImpactBurst(hitPoint, new Vector2(inwardDirX, 0f));
                }

                if (LeaseId == lease) wallCb?.Invoke(this, hitPoint);
                return;
            }

            _remainingLifetime -= dt;
            if (_remainingLifetime <= 0f)
            {
                ReturnToPool();
            }
        }

        public void ReturnToPool()
        {
            if (_isReturning)
            {
                return;
            }

            EndReturnWire();
            bool wasActive = _isActiveInPool;
            _isReturning = true;
            _isActiveInPool = false;
            _onHitTarget = null;
            _onWallHit = null;
            _hitDedup.Clear();

            if (_hitboxCollider != null)
            {
                _hitboxCollider.enabled = false;
            }

            if (_spriteRenderer != null)
            {
                _spriteRenderer.enabled = false;
                _spriteRenderer.flipY = false;
            }

            _travelAngleDeg = 0f;
            _animElapsed = 0f;
            _currentFrameIndex = -1;
            transform.rotation = Quaternion.identity;

            if (_trailRenderer != null)
            {
                _trailRenderer.emitting = false;
            }

            ClearTrail();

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

        private void ClearTrail()
        {
            if (_trailRenderer != null)
            {
                _trailRenderer.Clear();
            }

            TrailClearCount++;
            if (!_isActiveInPool)
            {
                PositionAtLastPreEnableClear = transform.position;
            }
        }

        private void EvaluateOverlapHit()
        {
            int hitCount = Physics2D.OverlapBox(_position, _hitboxSize, _travelAngleDeg, _contactFilter, _hitScratch);
            int pushDir = _velocity.x >= 0f ? 1 : -1;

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

                var info = new DamageInfo(
                    amount: _damage,
                    direction: pushDir,
                    knockback: 0f,
                    stun: 0f,
                    isCritical: false,
                    source: gameObject,
                    isProjectile: true,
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
            if (_hitboxCollider == null)
            {
                _hitboxCollider = GetComponent<BoxCollider2D>();
                if (_hitboxCollider == null)
                {
                    _hitboxCollider = gameObject.AddComponent<BoxCollider2D>();
                }
            }

            _hitboxCollider.isTrigger = true;

            if (_spriteRenderer == null)
            {
                _spriteRenderer = GetComponent<SpriteRenderer>();
            }

            if (_trailRenderer == null)
            {
                _trailRenderer = GetComponent<TrailRenderer>();
            }
        }

        private void ApplyOutboundSpriteFrame(bool forceApply)
        {
            if (_spriteRenderer == null)
            {
                return;
            }

            bool isShockwave = _visualStyle == EclipseBladeVisualStyle.GroundShockwave;
            Sprite[] frames = null;
            if (_data != null && _data.Vfx != null)
            {
                frames = isShockwave ? _data.Vfx.GroundShockwaveFrames : _data.Vfx.PlasmaCrescentFrames;
            }

            if (frames != null && frames.Length > 0)
            {
                int frameIndex = ((int)(_animElapsed * FrameRateFps)) % frames.Length;
                if (frameIndex < 0) frameIndex = 0;
                if (forceApply || frameIndex != _currentFrameIndex)
                {
                    _currentFrameIndex = frameIndex;
                    Sprite frame = frames[frameIndex];
                    if (frame != null)
                    {
                        _spriteRenderer.sprite = frame;
                    }

                    if (_fxAlphaMaterial != null && _spriteRenderer.sharedMaterial != _fxAlphaMaterial)
                    {
                        _spriteRenderer.sharedMaterial = _fxAlphaMaterial;
                    }

                    _spriteRenderer.color = _wireLease == LeaseId ? ReturnBladeTint : Color.white;
                }

                return;
            }

            if (forceApply)
            {
                _currentFrameIndex = 0;
                _spriteRenderer.sprite = Phase2VfxProceduralSprites.CrescentBlade;
                _spriteRenderer.color = _wireLease == LeaseId
                    ? ReturnBladeTint
                    : (isShockwave ? ShockwaveFallbackTint : CrescentFallbackTint);
            }
        }
    }

    // Diegetic wall-embedded vibrating blade + tight crimson crackle arcs right before whipping back.
    // Upper/lower jagged tripwires are kept strictly OFF (zero painted hitbox rails).
    internal sealed class CrossReturnWire
    {
        private const int CracklePointCount = 4;

        private readonly Vector3[] _cracklePts = new Vector3[CracklePointCount];
        private readonly LineRenderer _upperBacking, _lowerBacking;
        private readonly LineRenderer _upper, _lower;
        private readonly LineRenderer _crackleA, _crackleB;
        private readonly SpriteRenderer _embeddedBlade;
        private readonly bool _cue;
        private int _vibeStep;

        internal CrossReturnWire(
            Transform parent,
            SpriteRenderer style,
            bool cue,
            Material darkBackingMaterial = null,
            Material lightningArcMaterial = null)
        {
            _cue = cue;
            string name = cue ? "P2_ReturnCue_" : "P2_ReturnSnap_";
            Material backingMat = darkBackingMaterial != null ? darkBackingMaterial : style.sharedMaterial;
            Material arcMat = lightningArcMaterial != null ? lightningArcMaterial : style.sharedMaterial;
            _upperBacking = Bar(name + "UpperBacking", parent, style, backingMat, style.sortingOrder - 1, CracklePointCount);
            _lowerBacking = Bar(name + "LowerBacking", parent, style, backingMat, style.sortingOrder - 1, CracklePointCount);
            _upper = Bar(name + "Upper", parent, style, arcMat, style.sortingOrder, CracklePointCount);
            _lower = Bar(name + "Lower", parent, style, arcMat, style.sortingOrder, CracklePointCount);
            _crackleA = Bar(name + "CrackleA", parent, style, arcMat, style.sortingOrder + 1, CracklePointCount);
            _crackleB = Bar(name + "CrackleB", parent, style, arcMat, style.sortingOrder + 1, CracklePointCount);

            var bladeGo = new GameObject(name + "EmbeddedBlade") { layer = style.gameObject.layer };
            bladeGo.transform.SetParent(parent, false);
            _embeddedBlade = bladeGo.AddComponent<SpriteRenderer>();
            _embeddedBlade.sprite = Phase2VfxProceduralSprites.CrescentBlade;
            if (style.sharedMaterial != null) _embeddedBlade.sharedMaterial = style.sharedMaterial;
            _embeddedBlade.sortingLayerID = style.sortingLayerID;
            _embeddedBlade.sortingOrder = style.sortingOrder;
            _embeddedBlade.color = new Color(1.0f, 0.52f, 0.34f, 0.96f);
            _embeddedBlade.enabled = false;
        }

        internal void ApplyMaterials(Material darkBackingMaterial, Material lightningArcMaterial)
        {
            if (darkBackingMaterial != null)
            {
                if (_upperBacking != null) _upperBacking.sharedMaterial = darkBackingMaterial;
                if (_lowerBacking != null) _lowerBacking.sharedMaterial = darkBackingMaterial;
            }

            if (lightningArcMaterial != null)
            {
                if (_upper != null)
                {
                    _upper.sharedMaterial = lightningArcMaterial;
                    _upper.textureMode = LineTextureMode.Stretch;
                }

                if (_lower != null)
                {
                    _lower.sharedMaterial = lightningArcMaterial;
                    _lower.textureMode = LineTextureMode.Stretch;
                }

                if (_crackleA != null)
                {
                    _crackleA.sharedMaterial = lightningArcMaterial;
                    _crackleA.textureMode = LineTextureMode.Stretch;
                }

                if (_crackleB != null)
                {
                    _crackleB.sharedMaterial = lightningArcMaterial;
                    _crackleB.textureMode = LineTextureMode.Stretch;
                }
            }
        }

        private static LineRenderer Bar(
            string name,
            Transform parent,
            SpriteRenderer style,
            Material mat,
            int sortingOrder,
            int pointCount)
        {
            var go = new GameObject(name) { layer = style.gameObject.layer };
            go.transform.SetParent(parent, false);
            var bar = go.AddComponent<LineRenderer>();
            bar.enabled = false;
            if (mat != null) bar.sharedMaterial = mat;
            bar.sortingLayerID = style.sortingLayerID;
            bar.sortingOrder = sortingOrder;
            bar.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            bar.receiveShadows = false;
            bar.useWorldSpace = true;
            bar.textureMode = LineTextureMode.Stretch;
            bar.positionCount = pointCount;
            return bar;
        }

        internal void Draw(Vector2 center, Vector2 size, int direction)
        {
            // Keep upper/lower jagged tripwires strictly OFF.
            if (_upperBacking != null) _upperBacking.enabled = false;
            if (_lowerBacking != null) _lowerBacking.enabled = false;
            if (_upper != null) _upper.enabled = false;
            if (_lower != null) _lower.enabled = false;

            if (!_cue)
            {
                if (_embeddedBlade != null) _embeddedBlade.enabled = false;
                if (_crackleA != null) _crackleA.enabled = false;
                if (_crackleB != null) _crackleB.enabled = false;
                return;
            }

            _vibeStep++;
            float sign = (_vibeStep & 1) == 0 ? 1f : -1f;
            float wallX = center.x - direction * 0.46f;
            Vector2 anchor = new Vector2(wallX + sign * 0.03f, center.y + sign * 0.05f);

            if (_embeddedBlade != null)
            {
                _embeddedBlade.sprite = Phase2VfxProceduralSprites.CrescentBlade;
                _embeddedBlade.transform.position = new Vector3(anchor.x, anchor.y, 0f);
                float baseRot = direction >= 0 ? 0f : 180f;
                _embeddedBlade.transform.rotation = Quaternion.Euler(0f, 0f, baseRot + sign * 7.5f);
                _embeddedBlade.transform.localScale = new Vector3(0.95f, 0.85f, 1f);
                _embeddedBlade.color = new Color(1.0f, 0.48f, 0.30f, 0.96f);
                _embeddedBlade.enabled = true;
            }

            float glare = Mathf.Lerp(0.50f, 1f, Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale));
            DrawTightCrimsonArc(_crackleA, anchor, new Vector2(direction * 0.72f, 0.68f).normalized, 0.54f, sign, glare);
            DrawTightCrimsonArc(_crackleB, anchor, new Vector2(direction * 0.72f, -0.68f).normalized, 0.54f, -sign, glare);
        }

        private void DrawTightCrimsonArc(LineRenderer lr, Vector2 origin, Vector2 dir, float len, float jagSign, float glare)
        {
            if (lr == null) return;
            Vector2 perp = new Vector2(-dir.y, dir.x);
            for (int i = 0; i < CracklePointCount; i++)
            {
                float f = (float)i / (CracklePointCount - 1);
                float offset = (i == 0 || i == CracklePointCount - 1) ? 0f : ((i == 1 ? 0.11f : -0.09f) * jagSign);
                Vector2 pt = origin + dir * (len * f) + perp * offset;
                _cracklePts[i] = new Vector3(pt.x, pt.y, 0f);
            }

            lr.positionCount = CracklePointCount;
            lr.SetPositions(_cracklePts);
            lr.startWidth = 0.095f;
            lr.endWidth = 0.018f;
            lr.startColor = new Color(1.0f, 0.92f, 0.68f, 0.94f * glare);
            lr.endColor = new Color(0.92f, 0.18f, 0.24f, 0f);
            lr.enabled = true;
        }

        internal void Hide()
        {
            if (_upperBacking != null) _upperBacking.enabled = false;
            if (_lowerBacking != null) _lowerBacking.enabled = false;
            if (_upper != null) _upper.enabled = false;
            if (_lower != null) _lower.enabled = false;
            if (_crackleA != null) _crackleA.enabled = false;
            if (_crackleB != null) _crackleB.enabled = false;
            if (_embeddedBlade != null) _embeddedBlade.enabled = false;
        }
    }
}
