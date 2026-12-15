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
        private static readonly Color CrescentCoreColor = new Color(1.00f, 0.976f, 0.902f, 0.96f);   // #FFF9E6
        private static readonly Color CrescentBodyColor = new Color(0.850f, 0.200f, 0.360f, 0.90f);  // crimson-magenta
        private static readonly Color CrescentWakeColor = new Color(0.920f, 0.320f, 0.240f, 0.30f);

        private static readonly Color ShockwaveCoreColor = new Color(1.00f, 0.976f, 0.860f, 0.98f);  // #FFF9DB
        private static readonly Color ShockwaveBodyColor = new Color(0.920f, 0.240f, 0.200f, 0.94f); // molten crimson-amber
        private static readonly Color ShockwaveWakeColor = new Color(0.980f, 0.580f, 0.200f, 0.42f);

        [SerializeField] private BoxCollider2D _hitboxCollider;
        [SerializeField] private SpriteRenderer _spriteRenderer;
        [SerializeField] private TrailRenderer _trailRenderer;

        private readonly Collider2D[] _hitScratch = new Collider2D[8];
        private readonly HashSet<Health> _hitDedup = new HashSet<Health>(8);

        // Preallocated sprite-only layered outbound rig (ZERO LineRenderers under blade so CrossReturnWire stays isolated)
        private Transform _visualPivot;
        private SpriteRenderer _bodyCrescentRenderer;
        private SpriteRenderer _coreEdgeRenderer;
        private SpriteRenderer _wakeRenderer;
        private bool _visualRigBuilt;
        private BossSubEntityPools _pools;
        private EclipseBladeVisualStyle _visualStyle;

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
        public Vector2 HitboxSize => _hitboxSize;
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

        public void SetVisualVariant(EclipseBladeVisualStyle style)
        {
            _visualStyle = style;
            if (_isActiveInPool && !_wireLease.HasValue)
            {
                ApplyOutboundVisualRig();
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
                _spriteRenderer.flipX = velocity.x < 0f;
                // Keep original sprite & sharedMaterial untouched; dim oversized 8x5 prefab base sprite so hitbox-fitted crescent layers carry the read cleanly.
                _spriteRenderer.color = new Color(1f, 1f, 1f, 0f);
                _spriteRenderer.enabled = true;
            }

            if (_trailRenderer != null)
            {
                _trailRenderer.emitting = false;
                _trailRenderer.time = 0.085f;
                _trailRenderer.startWidth = Mathf.Clamp(_hitboxSize.y * 0.24f, 0.12f, 0.26f);
                _trailRenderer.endWidth = 0.01f;
            }

            ApplyOutboundVisualRig();

            // Snap transform & reset rotation BEFORE clearing trail and enabling GameObject to eliminate pooled smears.
            transform.SetPositionAndRotation(
                new Vector3(_position.x, _position.y, transform.position.z),
                Quaternion.identity);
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

        internal void PrewarmReturnWire(SpriteRenderer style)
        {
            _returnWire = new CrossReturnWire(transform, style, false);
        }

        // Explicit opt-in after Activate: no velocity, stage, hitbox or name heuristics.
        internal void ShowReturnWire()
        {
            if (!_isActiveInPool || _returnWire == null || _spriteRenderer == null || _wireLease.HasValue) return;
            _wireLease = LeaseId;
            _oldSpriteOff = _spriteRenderer.forceRenderingOff;
            _spriteRenderer.forceRenderingOff = true;
            SetOutboundVisualRigEnabled(false);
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
            }

            SetOutboundVisualRigEnabled(false);
            if (_visualPivot != null)
            {
                _visualPivot.localRotation = Quaternion.identity;
            }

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
            int hitCount = Physics2D.OverlapBox(_position, _hitboxSize, 0f, _contactFilter, _hitScratch);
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
                    _onHitTarget?.Invoke(targetHealth, info);
                }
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

            EnsureVisualRig();
        }

        private void EnsureVisualRig()
        {
            if (_visualRigBuilt)
            {
                return;
            }

            _visualRigBuilt = true;
            var pivotGo = new GameObject("P2_BladeVisualPivot") { layer = gameObject.layer };
            pivotGo.transform.SetParent(transform, false);
            _visualPivot = pivotGo.transform;

            Material mat = _spriteRenderer != null ? _spriteRenderer.sharedMaterial : null;
            int sortingLayerId = _spriteRenderer != null ? _spriteRenderer.sortingLayerID : SortingLayer.NameToID("VFX");

            _wakeRenderer = CreateChildSprite(_visualPivot, "P2_BladeWake", Phase2VfxProceduralSprites.SoftGlow, mat, sortingLayerId, 14);
            _bodyCrescentRenderer = CreateChildSprite(_visualPivot, "P2_BladeCrescentBody", Phase2VfxProceduralSprites.CrescentBlade, mat, sortingLayerId, 16);
            _coreEdgeRenderer = CreateChildSprite(_visualPivot, "P2_BladeCrescentCore", Phase2VfxProceduralSprites.CrescentBlade, mat, sortingLayerId, 18);
        }

        private SpriteRenderer CreateChildSprite(Transform parent, string name, Sprite sprite, Material mat, int sortingLayerId, int order)
        {
            var go = new GameObject(name) { layer = gameObject.layer };
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            if (mat != null) sr.sharedMaterial = mat;
            sr.sortingLayerID = sortingLayerId;
            sr.sortingOrder = order;
            sr.enabled = false;
            return sr;
        }

        private void ApplyOutboundVisualRig()
        {
            if (_visualPivot == null)
            {
                return;
            }

            float angleDeg = _velocity.sqrMagnitude > 0.0001f
                ? Mathf.Atan2(_velocity.y, _velocity.x) * Mathf.Rad2Deg
                : 0f;
            _visualPivot.localRotation = Quaternion.Euler(0f, 0f, angleDeg);

            bool isShockwave = _visualStyle == EclipseBladeVisualStyle.GroundShockwave;
            float glare = Mathf.Lerp(0.55f, 1.0f, Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale));
            Color bodyCol = isShockwave ? ShockwaveBodyColor : CrescentBodyColor;
            Color coreCol = isShockwave ? ShockwaveCoreColor : CrescentCoreColor;
            Color wakeCol = isShockwave ? ShockwaveWakeColor : CrescentWakeColor;
            wakeCol.a *= glare;

            float w = _hitboxSize.x;
            float h = _hitboxSize.y;

            if (_bodyCrescentRenderer != null)
            {
                _bodyCrescentRenderer.transform.localPosition = Vector3.zero;
                _bodyCrescentRenderer.transform.localScale = isShockwave
                    ? new Vector3(w * 1.15f, h * 1.16f, 1f)
                    : new Vector3(w * 0.95f, h * 1.12f, 1f);
                _bodyCrescentRenderer.color = bodyCol;
                _bodyCrescentRenderer.enabled = true;
            }

            if (_coreEdgeRenderer != null)
            {
                _coreEdgeRenderer.transform.localPosition = new Vector3(w * (isShockwave ? 0.14f : 0.11f), 0f, 0f);
                _coreEdgeRenderer.transform.localScale = isShockwave
                    ? new Vector3(w * 0.86f, h * 0.86f, 1f)
                    : new Vector3(w * 0.76f, h * 0.78f, 1f);
                _coreEdgeRenderer.color = coreCol;
                _coreEdgeRenderer.enabled = true;
            }

            if (_wakeRenderer != null)
            {
                _wakeRenderer.transform.localPosition = new Vector3(-w * 0.38f, isShockwave ? -h * 0.16f : 0f, 0f);
                _wakeRenderer.transform.localScale = isShockwave
                    ? new Vector3(w * 1.32f, h * 0.52f, 1f)
                    : new Vector3(w * 0.96f, h * 0.50f, 1f);
                _wakeRenderer.color = wakeCol;
                _wakeRenderer.enabled = true;
            }
        }

        private void SetOutboundVisualRigEnabled(bool enabled)
        {
            if (_bodyCrescentRenderer != null) _bodyCrescentRenderer.enabled = enabled;
            if (_coreEdgeRenderer != null) _coreEdgeRenderer.enabled = enabled;
            if (_wakeRenderer != null) _wakeRenderer.enabled = enabled;
        }
    }

    // One mirrored pair, prewarmed under the pool (tell) or a blade (live).
    // Coordinates are fractions of the real overlap rectangle, tail to inward tip.
    internal sealed class CrossReturnWire
    {
        private static readonly Vector2[] Stroke =
        {
            new(-.49f, .36f), new(-.415f, .36f), new(-.34f, .18f), new(-.296f, .36f),
            new(-.1f, .36f), new(-.02f, .18f), new(.022f, .36f),
            new(.204f, .36f), new(.282f, .18f), new(.326f, .36f), new(.48f, .035f)
        };

        private readonly Vector3[] _points = new Vector3[Stroke.Length];
        private readonly LineRenderer _upper, _lower;
        private readonly bool _cue;

        internal CrossReturnWire(Transform parent, SpriteRenderer style, bool cue)
        {
            _cue = cue;
            string name = cue ? "P2_ReturnCue_" : "P2_ReturnSnap_";
            _upper = Bar(name + "Upper", parent, style, cue);
            _lower = Bar(name + "Lower", parent, style, cue);
        }

        private static LineRenderer Bar(string name, Transform parent, SpriteRenderer style, bool cue)
        {
            var go = new GameObject(name) { layer = style.gameObject.layer };
            go.transform.SetParent(parent, false);
            var bar = go.AddComponent<LineRenderer>();
            bar.enabled = false;
            bar.sharedMaterial = style.sharedMaterial;
            bar.sortingLayerID = style.sortingLayerID;
            bar.sortingOrder = style.sortingOrder;
            bar.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            bar.receiveShadows = false;
            bar.useWorldSpace = true;
            bar.positionCount = Stroke.Length;
            bar.startColor = new Color32(242, 71, 71, cue ? (byte)142 : (byte)235);
            bar.endColor = new Color32(255, 204, 122, cue ? (byte)174 : (byte)255);
            return bar;
        }

        internal void Draw(Vector2 center, Vector2 size, int direction)
        {
            // The boss can move after Tick. Never derive world geometry from its child transform.
            float span = direction * size.x;
            float rise = size.y * (_cue ? .8f : 1f);
            float width = size.y * (_cue ? .10f : .17f);
            for (int sign = 1; sign >= -1; sign -= 2)
            {
                var bar = sign > 0 ? _upper : _lower;
                for (int i = 0; i < Stroke.Length; i++)
                    _points[i] = new Vector3(center.x + span * Stroke[i].x, center.y + sign * rise * Stroke[i].y, 0f);
                bar.widthMultiplier = width;
                bar.SetPositions(_points);
                bar.enabled = true;
            }
        }

        internal void Hide()
        {
            if (_upper != null) _upper.enabled = false;
            if (_lower != null) _lower.enabled = false;
        }
    }
}
