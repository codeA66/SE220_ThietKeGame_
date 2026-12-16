using System.Collections.Generic;
using DeadCells.Core;
using DeadCells.HUD;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Lightweight object-pooled floating damage number for Boss Death (zero dependency on Enemies.asmdef).
    /// Renders on sorting layer VFX using the curated style-bible serif font without banned font fallbacks.
    /// </summary>
    [RequireComponent(typeof(TextMesh))]
    public sealed class BossDamagePopup : MonoBehaviour
    {
        private const float Lifetime = 0.72f;
        private const float Gravity = 8.5f;
        private const float PunchDuration = 0.1f;
        private const int DefaultFontSize = 46;
        private const int VfxSortingOrder = 210;
        private const int PrewarmCount = 8;

        private static readonly string[] AllowedSerifFallbacks = { "Georgia", "Palatino Linotype", "Cambria" };
        private static readonly Stack<BossDamagePopup> s_pool = new Stack<BossDamagePopup>(PrewarmCount);
        private static readonly List<BossDamagePopup> s_active = new List<BossDamagePopup>(PrewarmCount);
        private static readonly int ColorPropertyId = Shader.PropertyToID("_Color");
        private static readonly Color NormalHitColor = new Color32(236, 224, 198, 255);
        private static readonly Color CriticalHitColor = new Color32(255, 190, 86, 255);
        private static readonly Color ShadowBaseColor = new Color32(10, 6, 14, 230); // #0A060E @ 0.90 alpha
        private static readonly Vector3 ShadowLocalOffset = new Vector3(0.045f, -0.055f, 0.01f);

        private static Font s_customFont;
        private static Font s_resolvedFont;
        private static MaterialPropertyBlock s_propertyBlock;

        private TextMesh _textMesh;
        private MeshRenderer _meshRenderer;
        private TextMesh _shadowTextMesh;
        private MeshRenderer _shadowMeshRenderer;
        private Transform _cachedTransform;
        private Vector2 _velocity;
        private Color _baseColor;
        private float _age;
        private bool _isActiveInPool;

        public static int ActiveCount => s_active.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_pool.Clear();
            s_active.Clear();
            s_customFont = null;
            s_resolvedFont = null;
            s_propertyBlock = null;
        }

        public static void SetCustomFont(Font font)
        {
            s_customFont = font;
            if (font != null)
            {
                s_resolvedFont = font;
            }
        }

        public static BossDamagePopup Spawn(Vector3 worldPosition, int amount, int direction, bool isCritical)
        {
            if (amount <= 0)
            {
                return null;
            }

            EnsureInitialized();

            BossDamagePopup popup = null;
            while (popup == null && s_pool.Count > 0)
            {
                popup = s_pool.Pop();
            }

            if (popup == null)
            {
                popup = CreateInstance();
            }

            popup.Activate(worldPosition, amount, direction, isCritical);
            return popup;
        }

        public static void ClearAllActive()
        {
            for (int i = s_active.Count - 1; i >= 0; i--)
            {
                BossDamagePopup popup = s_active[i];
                if (popup != null)
                {
                    popup.ReturnToPool();
                }
            }

            s_active.Clear();
        }

        public static void ClearPoolForTests()
        {
            for (int i = s_active.Count - 1; i >= 0; i--)
            {
                BossDamagePopup active = s_active[i];
                if (active != null)
                {
                    DestroySafe(active.gameObject);
                }
            }

            s_active.Clear();

            while (s_pool.Count > 0)
            {
                BossDamagePopup pooled = s_pool.Pop();
                if (pooled != null)
                {
                    DestroySafe(pooled.gameObject);
                }
            }
        }

        private void OnDestroy()
        {
            _isActiveInPool = false;
            s_active.Remove(this);
        }

        private void Update()
        {
            if (MenuPauseState.IsPaused)
            {
                return;
            }

            StepPopup(Time.unscaledDeltaTime);
        }

        public void StepPopup(float unscaledDt)
        {
            if (!_isActiveInPool || unscaledDt <= 0f)
            {
                return;
            }

            _age += unscaledDt;
            if (_age >= Lifetime)
            {
                ReturnToPool();
                return;
            }

            _velocity.y -= Gravity * unscaledDt;
            Vector3 pos = _cachedTransform.position;
            pos.x += _velocity.x * unscaledDt;
            pos.y += _velocity.y * unscaledDt;
            _cachedTransform.position = pos;

            float scale = _age < PunchDuration
                ? Mathf.Lerp(1.35f, 1.0f, _age / PunchDuration)
                : 1.0f;
            _cachedTransform.localScale = new Vector3(scale, scale, 1f);

            float fadeRatio = Mathf.Clamp01((_age - Lifetime * 0.45f) / (Lifetime * 0.55f));
            Color c = _baseColor;
            c.a = 1f - fadeRatio;
            ApplyColor(c);
        }

        private void Activate(Vector3 worldPosition, int amount, int direction, bool isCritical)
        {
            _isActiveInPool = true;
            _age = 0f;
            int pushDir = direction == 0 ? 1 : (direction < 0 ? -1 : 1);
            _velocity = new Vector2(pushDir * 1.4f, isCritical ? 4.2f : 3.4f);
            _baseColor = isCritical ? CriticalHitColor : NormalHitColor;

            _cachedTransform.position = worldPosition;
            _cachedTransform.localScale = new Vector3(1.35f, 1.35f, 1f);

            Font font = ResolveFont();
            if (_textMesh.font != font && font != null)
            {
                _textMesh.font = font;
                if (_meshRenderer != null && font.material != null)
                {
                    _meshRenderer.sharedMaterial = font.material;
                }
            }

            if (_shadowTextMesh != null && _shadowTextMesh.font != font && font != null)
            {
                _shadowTextMesh.font = font;
                if (_shadowMeshRenderer != null && font.material != null)
                {
                    _shadowMeshRenderer.sharedMaterial = font.material;
                }
            }

            string label = isCritical ? $"{amount}!" : amount.ToString();
            _textMesh.text = label;
            if (_shadowTextMesh != null)
            {
                _shadowTextMesh.text = label;
            }

            gameObject.SetActive(true);
            ApplyColor(_baseColor);
            s_active.Add(this);
        }

        private void ReturnToPool()
        {
            if (!_isActiveInPool)
            {
                return;
            }

            _isActiveInPool = false;
            s_active.Remove(this);
            if (gameObject != null)
            {
                gameObject.SetActive(false);
                s_pool.Push(this);
            }
        }

        private void ApplyColor(Color color)
        {
            if (_textMesh != null)
            {
                _textMesh.color = color;
            }

            if (s_propertyBlock == null)
            {
                s_propertyBlock = new MaterialPropertyBlock();
            }

            if (_meshRenderer != null)
            {
                _meshRenderer.GetPropertyBlock(s_propertyBlock);
                s_propertyBlock.SetColor(ColorPropertyId, color);
                _meshRenderer.SetPropertyBlock(s_propertyBlock);
            }

            Color shadowColor = ShadowBaseColor;
            shadowColor.a = ShadowBaseColor.a * color.a;
            if (_shadowTextMesh != null)
            {
                _shadowTextMesh.color = shadowColor;
            }

            if (_shadowMeshRenderer != null)
            {
                _shadowMeshRenderer.GetPropertyBlock(s_propertyBlock);
                s_propertyBlock.SetColor(ColorPropertyId, shadowColor);
                _shadowMeshRenderer.SetPropertyBlock(s_propertyBlock);
            }
        }

        private static void EnsureInitialized()
        {
            if (s_propertyBlock == null)
            {
                s_propertyBlock = new MaterialPropertyBlock();
            }

            ResolveFont();
        }

        private static Font ResolveFont()
        {
            if (s_customFont != null)
            {
                return s_customFont;
            }

            Font catalogFont = HudFontCatalog.LoadDisplayFont();
            if (catalogFont != null)
            {
                s_resolvedFont = catalogFont;
                return s_resolvedFont;
            }

            if (s_resolvedFont == null)
            {
#if !UNITY_WEBGL
                s_resolvedFont = Font.CreateDynamicFontFromOSFont(AllowedSerifFallbacks, DefaultFontSize);
#endif
                if (s_resolvedFont == null)
                {
                    s_resolvedFont = new Font("Georgia");
                }
            }

            return s_resolvedFont;
        }

        private static BossDamagePopup CreateInstance()
        {
            var go = new GameObject("BossDamagePopup");
            Font font = ResolveFont();

            TextMesh text = go.AddComponent<TextMesh>();
            text.font = font;
            text.fontSize = DefaultFontSize;
            text.characterSize = 0.08f;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.fontStyle = FontStyle.Bold;

            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null && font != null && font.material != null)
            {
                renderer.sharedMaterial = font.material;
                int vfxLayerId = SortingLayer.NameToID("VFX");
                if (vfxLayerId != 0)
                {
                    renderer.sortingLayerID = vfxLayerId;
                }

                renderer.sortingOrder = VfxSortingOrder;
            }

            var shadowGo = new GameObject("ShadowText");
            shadowGo.transform.SetParent(go.transform, false);
            shadowGo.transform.localPosition = ShadowLocalOffset;
            TextMesh shadowText = shadowGo.AddComponent<TextMesh>();
            shadowText.font = font;
            shadowText.fontSize = DefaultFontSize;
            shadowText.characterSize = 0.08f;
            shadowText.anchor = TextAnchor.MiddleCenter;
            shadowText.alignment = TextAlignment.Center;
            shadowText.fontStyle = FontStyle.Bold;
            shadowText.color = ShadowBaseColor;

            MeshRenderer shadowRenderer = shadowGo.GetComponent<MeshRenderer>();
            if (shadowRenderer != null && font != null && font.material != null)
            {
                shadowRenderer.sharedMaterial = font.material;
                int vfxLayerId = SortingLayer.NameToID("VFX");
                if (vfxLayerId != 0)
                {
                    shadowRenderer.sortingLayerID = vfxLayerId;
                }

                shadowRenderer.sortingOrder = VfxSortingOrder - 1;
            }

            BossDamagePopup popup = go.AddComponent<BossDamagePopup>();
            popup._textMesh = text;
            popup._meshRenderer = renderer;
            popup._shadowTextMesh = shadowText;
            popup._shadowMeshRenderer = shadowRenderer;
            popup._cachedTransform = go.transform;
            go.SetActive(false);
            return popup;
        }

        private static void DestroySafe(GameObject obj)
        {
            if (obj == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(obj);
            }
            else
            {
                DestroyImmediate(obj);
            }
        }
    }
}
