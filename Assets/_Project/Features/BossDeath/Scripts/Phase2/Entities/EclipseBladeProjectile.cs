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
        private bool _oldSpriteOff, _oldTrailOff;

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

        // Explicit opt-in after Activate: no velocity, stage, hitbox or name heuristics.
        internal void ShowReturnWire()
        {
            if (!_isActiveInPool || _returnWire == null || _spriteRenderer == null || _wireLease.HasValue) return;
            _wireLease = LeaseId;
            _oldSpriteOff = _spriteRenderer.forceRenderingOff;
            _spriteRenderer.forceRenderingOff = true;
            if (_trailRenderer != null)
            {
                _oldTrailOff = _trailRenderer.forceRenderingOff;
                _trailRenderer.forceRenderingOff = true;
            }
            DrawReturnWire();
        }

        private void DrawReturnWire()
        {
            if (_wireLease == LeaseId)
                _returnWire.Draw(_position, _hitboxSize, _velocity.x < 0f ? -1 : 1);
        }

        private void EndReturnWire()
        {
            if (!_wireLease.HasValue) return;
            _wireLease = null;
            _returnWire.Hide();
            if (_spriteRenderer != null) _spriteRenderer.forceRenderingOff = _oldSpriteOff;
            if (_trailRenderer != null) _trailRenderer.forceRenderingOff = _oldTrailOff;
        }

        public void Tick(float dt)
        {
            if (!_isActiveInPool || _isReturning || dt <= 0f)
            {
                return;
            }

            _position += _velocity * dt;
            transform.position = new Vector3(_position.x, _position.y, transform.position.z);

            if (!_wireLease.HasValue)
            {
                _animElapsed += dt;
                ApplyOutboundSpriteFrame(forceApply: false);
            }

            DrawReturnWire();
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

                    _spriteRenderer.color = Color.white;
                }

                return;
            }

            if (forceApply)
            {
                _currentFrameIndex = 0;
                _spriteRenderer.sprite = Phase2VfxProceduralSprites.CrescentBlade;
                _spriteRenderer.color = isShockwave ? ShockwaveFallbackTint : CrescentFallbackTint;
            }
        }
    }

    // One mirrored pair, prewarmed under the pool (tell) or a blade (live).
    // Coordinates are fractions of the real overlap rectangle, tail to inward tip (y = 2.4u crouchable gap).
    internal sealed class CrossReturnWire
    {
        private static readonly Color DarkBackingColor = new Color32(7, 4, 12, 232); // #07040C void backing
        private static readonly Vector2[] Stroke =
        {
            new(-.49f, .36f), new(-.415f, .36f), new(-.34f, .18f), new(-.296f, .36f),
            new(-.1f, .36f), new(-.02f, .18f), new(.022f, .36f),
            new(.204f, .36f), new(.282f, .18f), new(.326f, .36f), new(.48f, .035f)
        };

        private readonly Vector3[] _points = new Vector3[Stroke.Length];
        private readonly LineRenderer _upperBacking, _lowerBacking;
        private readonly LineRenderer _upper, _lower;
        private readonly bool _cue;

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
            _upperBacking = Bar(name + "UpperBacking", parent, style, backingMat, style.sortingOrder - 1, isBacking: true, cue);
            _lowerBacking = Bar(name + "LowerBacking", parent, style, backingMat, style.sortingOrder - 1, isBacking: true, cue);
            _upper = Bar(name + "Upper", parent, style, arcMat, style.sortingOrder, isBacking: false, cue);
            _lower = Bar(name + "Lower", parent, style, arcMat, style.sortingOrder, isBacking: false, cue);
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
            }
        }

        private static LineRenderer Bar(
            string name,
            Transform parent,
            SpriteRenderer style,
            Material mat,
            int sortingOrder,
            bool isBacking,
            bool cue)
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
            bar.positionCount = Stroke.Length;
            if (isBacking)
            {
                Color backing = DarkBackingColor;
                backing.a = cue ? 0.55f : 0.90f;
                bar.startColor = backing;
                bar.endColor = backing;
            }
            else
            {
                bar.startColor = new Color32(242, 71, 71, cue ? (byte)155 : (byte)245);
                bar.endColor = new Color32(255, 204, 122, cue ? (byte)185 : (byte)255);
            }

            return bar;
        }

        internal void Draw(Vector2 center, Vector2 size, int direction)
        {
            // The boss can move after Tick. Never derive world geometry from its child transform.
            float span = direction * size.x;
            float rise = size.y * (_cue ? .8f : 1f);
            float coreWidth = size.y * (_cue ? .14f : .24f);
            float backingWidth = coreWidth * 1.65f;
            for (int sign = 1; sign >= -1; sign -= 2)
            {
                var backing = sign > 0 ? _upperBacking : _lowerBacking;
                var bar = sign > 0 ? _upper : _lower;
                for (int i = 0; i < Stroke.Length; i++)
                    _points[i] = new Vector3(center.x + span * Stroke[i].x, center.y + sign * rise * Stroke[i].y, 0f);
                if (backing != null)
                {
                    backing.widthMultiplier = backingWidth;
                    backing.SetPositions(_points);
                    backing.enabled = true;
                }

                if (bar != null)
                {
                    bar.widthMultiplier = coreWidth;
                    bar.SetPositions(_points);
                    bar.enabled = true;
                }
            }
        }

        internal void Hide()
        {
            if (_upperBacking != null) _upperBacking.enabled = false;
            if (_lowerBacking != null) _lowerBacking.enabled = false;
            if (_upper != null) _upper.enabled = false;
            if (_lower != null) _lower.enabled = false;
        }
    }
}
