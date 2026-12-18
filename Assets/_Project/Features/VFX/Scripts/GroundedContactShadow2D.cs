using System;
using System.Reflection;
using UnityEngine;

namespace DeadCells.VFX
{
    /// <summary>
    /// Zero-GC grounded 2D contact shadow projected onto the floor below an actor.
    /// Renders on the Ground sorting layer (+5) so it sits cleanly above floor tiles and below Actors,
    /// scaling and fading smoothly with height above the surface.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GroundedContactShadow2D : MonoBehaviour
    {
        private const string GroundSortingLayerName = "Ground";
        private const int ShadowSortingOrder = 5;
        private const int SpriteWidth = 32;
        private const int SpriteHeight = 16;
        private const float SpritePpu = 32f;
        private const float MinHeightScale = 0.45f;
        private const float MinHeightAlpha = 0.10f;
        private const float SurfaceOffsetY = 0.02f;
        private const float RayOriginLift = 0.18f;

        [SerializeField] private Transform _target;
        [SerializeField] private LayerMask _groundMask;
        [SerializeField] private Vector2 _groundedScale = new Vector2(1.05f, 0.36f);
        [Range(0f, 1f)]
        [SerializeField] private float _groundedAlpha = 0.68f;
        [Min(0.25f)]
        [SerializeField] private float _maxHeightUnits = 5.5f;
        [SerializeField] private Color _shadowTint = new Color(0.02f, 0.02f, 0.06f, 1f);

        private readonly RaycastHit2D[] _hitBuffer = new RaycastHit2D[8];
        private ContactFilter2D _groundFilter;
        private bool _filterInitialized;

        private GameObject _shadowObject;
        private Transform _shadowTransform;
        private SpriteRenderer _shadowRenderer;

        private Transform _healthResolvedTarget;
        private Func<bool> _isAliveGetter;
        private Func<bool> _isDeadGetter;

        private static Texture2D s_shadowTexture;
        private static Sprite s_shadowSprite;
        private static Func<bool> s_menuPausedGetter;
        private static bool s_menuPausedResolved;

        public SpriteRenderer ShadowRenderer => _shadowRenderer;
        public Vector2 GroundedScale => _groundedScale;
        public float GroundedAlpha => _groundedAlpha;
        public float MaxHeightUnits => _maxHeightUnits;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            if (s_shadowSprite != null)
                DestroyStaticObject(s_shadowSprite);
            if (s_shadowTexture != null)
                DestroyStaticObject(s_shadowTexture);
            s_shadowSprite = null;
            s_shadowTexture = null;
            s_menuPausedGetter = null;
            s_menuPausedResolved = false;
        }

        private static void DestroyStaticObject(UnityEngine.Object obj)
        {
            if (obj == null)
                return;
            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
        }

        /// <summary>
        /// Configures target tracking, ground layer mask, grounded dimensions, alpha, and max projection height.
        /// </summary>
        public void Configure(
            Transform target,
            LayerMask groundMask,
            Vector2 groundedScale,
            float groundedAlpha = 0.68f,
            float maxHeightUnits = 5.5f)
        {
            _target = target != null ? target : transform;
            _groundMask = groundMask;
            _groundedScale = new Vector2(Mathf.Max(0.05f, groundedScale.x), Mathf.Max(0.05f, groundedScale.y));
            _groundedAlpha = Mathf.Clamp01(groundedAlpha);
            _maxHeightUnits = Mathf.Max(0.25f, maxHeightUnits);

            RebuildGroundFilter();
            ResolveTargetHealth(_target);
            if (Application.isPlaying)
            {
                EnsureShadowRenderer();
                UpdateShadow();
            }
        }

        /// <summary>Forces an immediate shadow projection refresh (useful in deterministic tests).</summary>
        public void RefreshNow()
        {
            if (_target == null)
                _target = transform;
            if (!_filterInitialized)
                RebuildGroundFilter();
            if (_healthResolvedTarget != _target)
                ResolveTargetHealth(_target);
            EnsureShadowRenderer();
            UpdateShadow();
        }

        private void Awake()
        {
            if (_target == null)
                _target = transform;
            RebuildGroundFilter();
            ResolveTargetHealth(_target);
            EnsureShadowRenderer();
        }

        private void OnEnable()
        {
            if (_target == null)
                _target = transform;
            EnsureShadowRenderer();
            UpdateShadow();
        }

        private void LateUpdate()
        {
            UpdateShadow();
        }

        private void OnDisable()
        {
            if (_shadowRenderer != null)
                _shadowRenderer.enabled = false;
        }

        private void OnDestroy()
        {
            if (_shadowObject != null)
            {
                if (Application.isPlaying)
                    Destroy(_shadowObject);
                else
                    DestroyImmediate(_shadowObject);
                _shadowObject = null;
                _shadowTransform = null;
                _shadowRenderer = null;
            }
        }

        private void UpdateShadow()
        {
            if (_shadowRenderer == null)
                EnsureShadowRenderer();
            if (_shadowRenderer == null)
                return;

            if (_target == null || !_target.gameObject.activeInHierarchy || IsTargetDead())
            {
                _shadowRenderer.enabled = false;
                return;
            }

            if (IsMenuPaused())
                return;

            if (!_filterInitialized)
                RebuildGroundFilter();
            if (_healthResolvedTarget != _target)
                ResolveTargetHealth(_target);

            Vector3 targetPos = _target.position;
            Vector2 rayOrigin = new Vector2(targetPos.x, targetPos.y + RayOriginLift);
            float rayDistance = _maxHeightUnits + RayOriginLift;

            // Unity 6 zero-GC raycast into cached 8-slot buffer (triggers excluded via ContactFilter2D).
            int hitCount = Physics2D.Raycast(rayOrigin, Vector2.down, _groundFilter, _hitBuffer, rayDistance);
            bool foundGround = false;
            RaycastHit2D bestHit = default;
            float bestDistance = float.PositiveInfinity;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit2D candidate = _hitBuffer[i];
                if (candidate.collider == null || candidate.collider.isTrigger)
                    continue;
                Transform hitTransform = candidate.collider.transform;
                if (hitTransform == _target || hitTransform.IsChildOf(_target))
                    continue;
                if (candidate.distance < bestDistance)
                {
                    bestDistance = candidate.distance;
                    bestHit = candidate;
                    foundGround = true;
                }
            }

            if (!foundGround)
            {
                _shadowRenderer.enabled = false;
                return;
            }

            float height = Mathf.Max(0f, targetPos.y - bestHit.point.y);
            if (height > _maxHeightUnits)
            {
                _shadowRenderer.enabled = false;
                return;
            }

            float heightRatio = Mathf.Clamp01(height / _maxHeightUnits);
            float scaleFactor = Mathf.Lerp(1f, MinHeightScale, heightRatio);
            float alpha = Mathf.Lerp(_groundedAlpha, MinHeightAlpha, heightRatio);

            _shadowTransform.position = new Vector3(targetPos.x, bestHit.point.y + SurfaceOffsetY, targetPos.z);
            _shadowTransform.rotation = Quaternion.identity;

            Transform parent = _shadowTransform.parent;
            Vector3 parentScale = parent != null ? parent.lossyScale : Vector3.one;
            float invParentX = Mathf.Abs(parentScale.x) > 1e-4f ? 1f / Mathf.Abs(parentScale.x) : 1f;
            float invParentY = Mathf.Abs(parentScale.y) > 1e-4f ? 1f / Mathf.Abs(parentScale.y) : 1f;
            _shadowTransform.localScale = new Vector3(
                _groundedScale.x * scaleFactor * invParentX,
                _groundedScale.y * scaleFactor * invParentY,
                1f);

            _shadowRenderer.color = new Color(_shadowTint.r, _shadowTint.g, _shadowTint.b, alpha);
            _shadowRenderer.enabled = true;
        }

        private void RebuildGroundFilter()
        {
            int mask = _groundMask.value != 0
                ? _groundMask.value
                : LayerMask.GetMask("Ground", "Platform", "OneWayPlatform", "Default");

            if (_target != null)
            {
                int actorLayer = _target.gameObject.layer;
                if (actorLayer > 0)
                    mask &= ~(1 << actorLayer);
            }

            _groundFilter = new ContactFilter2D
            {
                useLayerMask = true,
                useTriggers = false,
            };
            _groundFilter.SetLayerMask(mask);
            _filterInitialized = true;
        }

        private void EnsureShadowRenderer()
        {
            if (_shadowRenderer != null)
                return;

            Transform existing = transform.Find("ContactShadow");
            if (existing != null)
            {
                _shadowObject = existing.gameObject;
                _shadowTransform = existing;
                _shadowRenderer = existing.GetComponent<SpriteRenderer>();
                if (_shadowRenderer == null)
                    _shadowRenderer = _shadowObject.AddComponent<SpriteRenderer>();
            }
            else
            {
                _shadowObject = new GameObject("ContactShadow");
                _shadowTransform = _shadowObject.transform;
                _shadowTransform.SetParent(transform, false);
                _shadowRenderer = _shadowObject.AddComponent<SpriteRenderer>();
            }

            _shadowRenderer.sprite = GetOrCreateShadowSprite();
            if (RuntimeSprites.UnlitMaterial != null)
                _shadowRenderer.sharedMaterial = RuntimeSprites.UnlitMaterial;

            int groundLayerId = SortingLayer.NameToID(GroundSortingLayerName);
            if (groundLayerId != 0)
                _shadowRenderer.sortingLayerID = groundLayerId;
            _shadowRenderer.sortingOrder = ShadowSortingOrder;
            _shadowRenderer.enabled = false;
        }

        private void ResolveTargetHealth(Transform target)
        {
            _healthResolvedTarget = target;
            _isAliveGetter = null;
            _isDeadGetter = null;
            if (target == null)
                return;

            MonoBehaviour[] components = target.GetComponents<MonoBehaviour>();
            for (int i = 0; i < components.Length; i++)
            {
                MonoBehaviour component = components[i];
                if (component == null)
                    continue;
                Type type = component.GetType();
                if (!string.Equals(type.Name, "Health", StringComparison.Ordinal))
                    continue;

                PropertyInfo isAliveProp = type.GetProperty("IsAlive", BindingFlags.Public | BindingFlags.Instance);
                if (isAliveProp != null && isAliveProp.PropertyType == typeof(bool) && isAliveProp.GetMethod != null)
                {
                    _isAliveGetter = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), component, isAliveProp.GetMethod);
                    return;
                }

                PropertyInfo isDeadProp = type.GetProperty("IsDead", BindingFlags.Public | BindingFlags.Instance);
                if (isDeadProp != null && isDeadProp.PropertyType == typeof(bool) && isDeadProp.GetMethod != null)
                {
                    _isDeadGetter = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), component, isDeadProp.GetMethod);
                    return;
                }
            }
        }

        private bool IsTargetDead()
        {
            if (_isAliveGetter != null)
                return !_isAliveGetter();
            if (_isDeadGetter != null)
                return _isDeadGetter();
            return false;
        }

        private static bool IsMenuPaused()
        {
            if (!s_menuPausedResolved)
            {
                s_menuPausedResolved = true;
                Type menuPauseType = Type.GetType("DeadCells.Core.MenuPauseState, Core", false);
                if (menuPauseType == null)
                {
                    Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                    for (int i = 0; i < assemblies.Length; i++)
                    {
                        menuPauseType = assemblies[i].GetType("DeadCells.Core.MenuPauseState", false);
                        if (menuPauseType != null)
                            break;
                    }
                }

                if (menuPauseType != null)
                {
                    PropertyInfo prop = menuPauseType.GetProperty("IsPaused", BindingFlags.Public | BindingFlags.Static);
                    if (prop != null && prop.PropertyType == typeof(bool) && prop.GetMethod != null)
                        s_menuPausedGetter = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), prop.GetMethod);
                }
            }

            return s_menuPausedGetter != null && s_menuPausedGetter();
        }

        private static Sprite GetOrCreateShadowSprite()
        {
            if (s_shadowSprite != null && s_shadowTexture != null)
                return s_shadowSprite;

            s_shadowTexture = new Texture2D(SpriteWidth, SpriteHeight, TextureFormat.RGBA32, false, false)
            {
                name = "GroundedContactShadow_Tex",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };

            var pixels = new Color32[SpriteWidth * SpriteHeight];
            float halfW = (SpriteWidth - 1) * 0.5f;
            float halfH = (SpriteHeight - 1) * 0.5f;

            for (int y = 0; y < SpriteHeight; y++)
            {
                float ny = (y - halfH) / halfH;
                for (int x = 0; x < SpriteWidth; x++)
                {
                    float nx = (x - halfW) / halfW;
                    float radial = Mathf.Sqrt(nx * nx + ny * ny);
                    float falloff = Mathf.Clamp01(1f - radial);
                    // Crisp pixel-art core with soft stepped feathering toward the oval rim.
                    float alpha = Mathf.Pow(falloff, 1.35f);
                    alpha = Mathf.Round(alpha * 6f) / 6f;
                    pixels[y * SpriteWidth + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }

            s_shadowTexture.SetPixels32(pixels);
            s_shadowTexture.Apply(false, true);

            s_shadowSprite = Sprite.Create(
                s_shadowTexture,
                new Rect(0f, 0f, SpriteWidth, SpriteHeight),
                new Vector2(0.5f, 0.5f),
                SpritePpu);
            s_shadowSprite.name = "GroundedContactShadow_Sprite";
            s_shadowSprite.hideFlags = HideFlags.HideAndDontSave;
            return s_shadowSprite;
        }
    }
}
